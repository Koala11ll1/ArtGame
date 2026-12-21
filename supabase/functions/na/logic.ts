// The public server list and accounts: password reset by mail, achievements and hours, friends and chat.
import { Buffer } from "node:buffer";
import { createHash, randomBytes, randomInt, scryptSync, timingSafeEqual } from "node:crypto";

export type Row = Record<string, any>;
/** One statement with $1, $2... placeholders, in order of first use. */
export type Db = (sql: string, params?: unknown[]) => Promise<Row[]>;
export type Mail = (to: string, subject: string, text: string) => Promise<void>;
type Body = Record<string, unknown>;

const EMAIL = /^[^@\s]{1,64}@[^@\s]{1,190}\.[^@\s]{2,}$/;
const ONLINE = 45, CODE_LIFE = 900, MAX_ACCOUNTS = 10000, HISTORY = 100, TTL = 75, MAX_SERVERS = 100;

/** An answer the game shows to the player; the text is a key it translates. */
export class Refused extends Error {}

const now = () => Date.now() / 1000;
const sha = (text: string) => createHash("sha256").update(text).digest("hex");
const scrypt = (password: string, salt: string) =>
  scryptSync(password, Buffer.from(salt, "hex"), 64, { N: 2 ** 14, r: 8, p: 1 }).toString("hex");
const newSalt = () => randomBytes(16).toString("hex");

async function limit(db: Db, what: string, who: unknown, most: number, window: number) {
  const key = `${what}:${who}`, t = now();
  await db("delete from na_attempts where at < $1", [t - 3600]);
  await db("insert into na_attempts(key, at) values($1, $2)", [key, t]);
  const [{ n }] = await db("select count(*) as n from na_attempts where key = $1 and at > $2", [key, t - window]);
  if (Number(n) > most) throw new Refused("too_many");
}

function textOf(body: Body, name: string, most = 200): string {
  const value = body[name];
  if (typeof value !== "string" || value.length > most) throw new Refused("bad_request");
  return value;
}

const emailOf = (body: Body) => textOf(body, "email").trim().toLowerCase();
const nickOf = (body: Body) => textOf(body, "nick").split(/\s+/).filter(Boolean).join(" ");

function newPassword(body: Body) {
  const password = textOf(body, "password");
  if ([...password].length < 8) throw new Refused("weak_password");
  return password;
}

async function signIn(db: Db, userId: number) {
  const token = randomBytes(32).toString("base64url");
  await db("insert into na_sessions(token, user_id) values($1, $2)", [sha(token), userId]);
  return { token, me: await profile(db, userId) };
}

async function profile(db: Db, userId: number) {
  const [u] = await db("select * from na_users where id = $1", [userId]);
  const rows = await db(`select u.id, u.nick, u.seen, u.seconds, f.accepted, f.a,
      (select count(*) from na_messages m where m.sender = u.id and m.receiver = $1 and m.seen = 0) as unread
    from na_friends f join na_users u on u.id = case when f.a = $1 then f.b else f.a end
    where f.a = $1 or f.b = $1 order by u.nick_key`, [userId]);
  const friends = rows.map((f) => {
    // accepted friends; "incoming" waits for my answer, "outgoing" for theirs
    const state = f.accepted ? "friend" : Number(f.a) === userId ? "outgoing" : "incoming";
    return {
      id: Number(f.id), nick: f.nick, state, unread: Number(f.unread),
      online: state === "friend" && now() - f.seen < ONLINE, seconds: state === "friend" ? Number(f.seconds) : 0,
    };
  });
  return {
    id: Number(u.id), nick: u.nick, email: u.email, gameKey: u.game_key, seconds: Number(u.seconds),
    achievements: JSON.parse(u.achievements), friends, look: u.look,
  };
}

async function sendCode(db: Db, mail: Mail, email: string, subject: string, unasked: string) {
  const code = String(randomInt(10 ** 6)).padStart(6, "0");
  await mail(email, subject, `Код: ${code}\n\nВін діє 15 хвилин. ${unasked}`);
  await db(`insert into na_codes(email, code, expires, tries) values($1, $2, $3, 0)
    on conflict(email) do update set code = excluded.code, expires = excluded.expires, tries = 0`,
    [email, sha(code), now() + CODE_LIFE]);
}

async function checkCode(db: Db, body: Body, email: string, ip: string) {
  const code = textOf(body, "code", 10).trim();
  await limit(db, "confirm_ip", ip, 30, 900);
  // counting the try and reading the code is one statement, so parallel guesses cannot exceed five
  const [row] = await db(`update na_codes set tries = tries + 1
    where email = $1 and tries < 5 and expires > $2 returning code`, [email, now()]);
  if (!row || row.code !== sha(code)) throw new Refused("bad_code");
}

/** Without a code: mails one to the address. With it: creates the account. */
async function register(db: Db, body: Body, ip: string, mail: Mail) {
  const email = emailOf(body), nick = nickOf(body), password = newPassword(body);
  if (!EMAIL.test(email)) throw new Refused("bad_email");
  const length = [...nick].length;
  if (length < 2 || length > 16 || /\p{C}/u.test(nick)) throw new Refused("bad_nick");
  const [{ n }] = await db("select count(*) as n from na_users");
  if (Number(n) >= MAX_ACCOUNTS) throw new Refused("too_many");
  if (!body.code) {
    await limit(db, "register", ip, 10, 3600);
    await limit(db, "register_mail", email, 3, 900);
    if ((await db("select 1 from na_users where email = $1", [email])).length) throw new Refused("email_taken");
    if ((await db("select 1 from na_users where nick_key = $1", [nick.toLowerCase()])).length) throw new Refused("nick_taken");
    await sendCode(db, mail, email, "Нічна артилерія: підтвердження пошти", "Якщо ти не реєструвався, нічого не роби.");
    return {};
  }
  await checkCode(db, body, email, ip);
  const salt = newSalt();
  const gameKey = String((randomBytes(8).readBigUInt64BE() >> 2n) + 1n);
  const [created] = await db(`insert into na_users(email, nick, nick_key, salt, hash, game_key)
    values($1, $2, $3, $4, $5, $6) on conflict do nothing returning id`,
    [email, nick, nick.toLowerCase(), salt, scrypt(password, salt), gameKey]);
  if (!created) {
    const taken = await db("select 1 from na_users where email = $1", [email]);
    throw new Refused(taken.length ? "email_taken" : "nick_taken");
  }
  await db("delete from na_codes where email = $1", [email]);
  return await signIn(db, Number(created.id));
}

async function login(db: Db, body: Body, ip: string) {
  const email = emailOf(body), password = textOf(body, "password");
  await limit(db, "login", email, 10, 900);
  await limit(db, "login_ip", ip, 40, 900);
  const [u] = await db("select id, salt, hash from na_users where email = $1", [email]);
  if (!u || !timingSafeEqual(Buffer.from(u.hash, "hex"), Buffer.from(scrypt(password, u.salt), "hex"))) {
    throw new Refused("wrong_login");
  }
  return await signIn(db, Number(u.id));
}

async function resetRequest(db: Db, body: Body, ip: string, mail: Mail) {
  const email = emailOf(body);
  await limit(db, "reset", email, 3, 900);
  await limit(db, "reset_ip", ip, 10, 900);
  if (!(await db("select 1 from na_users where email = $1", [email])).length) throw new Refused("no_account");
  await sendCode(db, mail, email, "Нічна артилерія: код для нового пароля", "Якщо ти не просив міняти пароль, нічого не роби.");
  return {};
}

async function resetConfirm(db: Db, body: Body, ip: string) {
  const email = emailOf(body), password = newPassword(body);
  await checkCode(db, body, email, ip);
  const salt = newSalt();
  const [u] = await db("update na_users set salt = $1, hash = $2 where email = $3 returning id",
    [salt, scrypt(password, salt), email]);
  await db("delete from na_codes where email = $1", [email]);
  await db("delete from na_sessions where user_id = $1", [u.id]); // whoever knew the old password is out
  return await signIn(db, Number(u.id));
}

/** Hours and achievement progress only grow. shortcut: the game reports them itself, so a modified game can lie. */
async function sync(db: Db, userId: number, body: Body) {
  const [u] = await db("select achievements from na_users where id = $1", [userId]);
  const add = Number.isInteger(body.addSeconds) ? Math.max(0, Math.min(body.addSeconds as number, 86400)) : 0;
  const mine: Record<string, number> = JSON.parse(u.achievements);
  const theirs = body.achievements ?? {};
  if (typeof theirs !== "object" || Array.isArray(theirs)) throw new Refused("bad_request");
  for (const [key, value] of Object.entries(theirs as object).slice(0, 100)) {
    if (/^[a-z0-9_]{1,32}$/.test(key) && typeof value === "number" && value > 0 && value < 1e9) {
      mine[key] = Math.max(Object.hasOwn(mine, key) ? mine[key] : 0, value);
    }
  }
  const look = body.look;
  if (typeof look === "string" && /^[0-9A-F]{2,32}$/.test(look)) {
    await db("update na_users set look = $1 where id = $2", [look, userId]);
  }
  await db("update na_users set seconds = seconds + $1, achievements = $2, seen = $3 where id = $4",
    [add, JSON.stringify(Object.fromEntries(Object.entries(mine).slice(0, 100))), now(), userId]);
  return { me: await profile(db, userId) };
}

/** Asks by nick; asking someone who already asked me accepts. */
async function befriend(db: Db, userId: number, body: Body) {
  const [found] = await db("select id from na_users where nick_key = $1", [nickOf(body).toLowerCase()]);
  if (!found) throw new Refused("no_such_nick");
  const other = Number(found.id);
  if (other === userId) throw new Refused("bad_request");
  await limit(db, "friend", userId, 30, 600);
  const accepted = await db("update na_friends set accepted = 1 where a = $1 and b = $2 returning a", [other, userId]);
  if (!accepted.length) {
    await db("insert into na_friends(a, b, accepted) values($1, $2, 0) on conflict do nothing", [userId, other]);
  }
  return { me: await profile(db, userId) };
}

function idOf(body: Body): number {
  if (!Number.isSafeInteger(body.id)) throw new Refused("bad_request");
  return body.id as number;
}

async function unfriend(db: Db, userId: number, body: Body) {
  await db("delete from na_friends where (a = $1 and b = $2) or (a = $2 and b = $1)", [userId, idOf(body)]);
  return { me: await profile(db, userId) };
}

/** Sends the text when there is one; always answers with the last messages of the two. */
async function chat(db: Db, userId: number, body: Body) {
  const other = idOf(body);
  const friends = await db(`select 1 from na_friends
    where accepted = 1 and ((a = $1 and b = $2) or (a = $2 and b = $1))`, [userId, other]);
  if (!friends.length) throw new Refused("not_friend");
  if (body.text) {
    const line = [...textOf(body, "text", 500).trim()].slice(0, 200).join("");
    await limit(db, "chat", userId, 30, 30);
    if (line) {
      await db("insert into na_messages(sender, receiver, text, at) values($1, $2, $3, $4)", [userId, other, line, now()]);
    }
  }
  await db("update na_messages set seen = 1 where sender = $1 and receiver = $2", [other, userId]);
  const rows = await db(`select sender, text, at from na_messages
    where (sender = $1 and receiver = $2) or (sender = $2 and receiver = $1) order by id desc limit ${HISTORY}`,
    [userId, other]);
  return { messages: rows.reverse().map((r) => ({ mine: Number(r.sender) === userId, text: r.text, at: Math.trunc(r.at) })) };
}

/** Erases the account and everything tied to it: sessions, friends, messages both ways, codes. Asks for the password again. */
async function deleteAccount(db: Db, userId: number, body: Body) {
  const password = textOf(body, "password");
  await limit(db, "delete", userId, 5, 900);
  const [u] = await db("select email, salt, hash from na_users where id = $1", [userId]);
  if (!u || !timingSafeEqual(Buffer.from(u.hash, "hex"), Buffer.from(scrypt(password, u.salt), "hex"))) {
    throw new Refused("wrong_login");
  }
  await db("delete from na_messages where sender = $1 or receiver = $1", [userId]);
  await db("delete from na_friends where a = $1 or b = $1", [userId]);
  await db("delete from na_sessions where user_id = $1", [userId]);
  await db("delete from na_codes where email = $1", [u.email]);
  await db("delete from na_users where id = $1", [userId]);
  return { deleted: true };
}

// A crash report the player agreed to send: no account, no address kept with it.
async function report(db: Db, body: Body, ip: string) {
  await limit(db, "report", ip, 5, 3600);
  await db("insert into na_reports(version, os, body, at) values($1, $2, $3, $4)",
    [textOf(body, "version", 40), textOf(body, "os", 200), textOf(body, "text", 20000), now()]);
  await db("delete from na_reports where id not in (select id from na_reports order by id desc limit 500)");
  return {};
}

const OPEN: Record<string, (db: Db, body: Body, ip: string, mail: Mail) => Promise<object>> = {
  register, login, reset: resetRequest, newpass: resetConfirm, report,
};
const SIGNED: Record<string, (db: Db, userId: number, body: Body) => Promise<object>> = {
  sync, friend: befriend, unfriend, chat, delete: deleteAccount,
};

/** [status, answer] for POST /api/<action>. */
export async function handle(db: Db, action: string, body: unknown, token: string, ip: string, mail: Mail):
  Promise<[number, object]> {
  try {
    if (typeof body !== "object" || body === null || Array.isArray(body)) throw new Refused("bad_request");
    if (Object.hasOwn(OPEN, action)) return [200, await OPEN[action](db, body as Body, ip, mail)];
    if (action === "logout" || Object.hasOwn(SIGNED, action)) {
      const [session] = await db("select user_id from na_sessions where token = $1", [sha(token)]);
      if (!session) return [401, { error: "signed_out" }];
      if (action === "logout") {
        await db("delete from na_sessions where token = $1", [sha(token)]);
        return [200, {}];
      }
      return [200, await SIGNED[action](db, Number(session.user_id), body as Body)];
    }
    return [404, { error: "bad_request" }];
  } catch (e) {
    if (e instanceof Refused) return [400, { error: e.message }];
    console.error("request failed:", e);
    return [400, { error: "bad_request" }];
  }
}

export async function servers(db: Db) {
  const rows = await db("select * from na_servers where seen > $1 order by official desc, seen desc limit 100", [now() - TTL]);
  return rows.map((r) => ({
    name: r.name, address: r.address, players: r.players, inMatch: !!r.in_match, protocol: r.protocol, official: !!r.official,
  }));
}

/** Keeps only the known fields, cut to size; false for junk or a full list. */
export async function announce(db: Db, body: any, officialToken = ""): Promise<boolean> {
  const { name, address, players, inMatch, protocol, token } = body ?? {};
  if (typeof name !== "string" || typeof address !== "string" || !address || typeof inMatch !== "boolean" ||
    !Number.isInteger(players) || !Number.isInteger(protocol) || Math.abs(protocol) > 1e6) return false;
  const at = address.slice(0, 80);
  await db("delete from na_servers where seen <= $1", [now() - TTL]);
  const [{ n }] = await db("select count(*) as n from na_servers where address <> $1", [at]);
  if (Number(n) >= MAX_SERVERS) return false;
  const official = officialToken !== "" && typeof token === "string" && sha(token) === sha(officialToken) ? 1 : 0;
  // Nobody without the token may rename or unmark an official entry by announcing its address
  await db(`insert into na_servers(address, name, players, in_match, protocol, seen, official) values($1, $2, $3, $4, $5, $6, $7)
    on conflict(address) do update set name = excluded.name, players = excluded.players,
      in_match = excluded.in_match, protocol = excluded.protocol, seen = excluded.seen, official = excluded.official
      where na_servers.official = 0 or excluded.official = 1`,
    [at, name.slice(0, 40), Math.max(0, Math.min(players, 100)), inMatch ? 1 : 0, protocol, now(), official]);
  return true;
}
