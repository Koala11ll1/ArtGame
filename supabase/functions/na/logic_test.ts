// deno test --allow-read supabase/  (runs the real schema on the built-in SQLite, nothing to install)
import assert from "node:assert/strict";
import { DatabaseSync } from "node:sqlite";
import { announce, type Db, handle, type Mail, servers } from "./logic.ts";

function open(): Db {
  const sqlite = new DatabaseSync(":memory:");
  sqlite.exec(Deno.readTextFileSync(new URL("../../schema.sql", import.meta.url))
    .replaceAll("bigint generated always as identity primary key", "integer primary key")
    .replace(/^alter table .*$/gm, ""));
  return (sql, params = []) => {
    const named = Object.fromEntries(params.map((v, i) => [`$${i + 1}`, v as any]));
    const statement = sqlite.prepare(sql);
    return Promise.resolve((params.length ? statement.all(named) : statement.all()) as any[]);
  };
}

Deno.test("crash reports", async () => {
  const db = open();
  const mail: Mail = () => Promise.resolve();
  const send = (body: object) => handle(db, "report", body, "", "2.2.2.2", mail);
  assert.deepEqual(await send({ version: "0.5.4", os: "Windows", text: "boom" }), [200, {}]);
  assert.equal((await db("select body from na_reports"))[0].body, "boom");
  assert.equal((await send({ version: "0.5.4", os: "Windows", text: "x".repeat(20001) }))[0], 400);
  for (let i = 0; i < 3; i++) await send({ version: "", os: "", text: "" });
  assert.deepEqual(await send({ version: "", os: "", text: "" }), [400, { error: "too_many" }]);
});

Deno.test("accounts", async () => {
  const db = open();
  const sent: string[] = [];
  const mail: Mail = (_to, _subject, text) => (sent.push(text), Promise.resolve());
  const call = async (action: string, token = "", body: object = {}) =>
    await handle(db, action, body, token, "1.1.1.1", mail) as [number, any];
  const error = async (action: string, body: object) => (await call(action, "", body))[1].error;
  const reg = (email: string, nick: string, password = "12345678") => ({ email, nick, password });
  // both steps: ask for the code, then send it back
  const signUp = async (email: string, nick: string) => {
    await call("register", "", reg(email, nick));
    return await call("register", "", { ...reg(email, nick), code: sent.at(-1)!.split(/\s+/)[1] });
  };

  // nothing is created until the mailed code comes back
  assert.deepEqual(await call("register", "", reg("A@x.com ", "Olena")), [200, {}]);
  assert.equal(await error("login", { email: "a@x.com", password: "12345678" }), "wrong_login");
  const mailed = sent[0].split(/\s+/)[1];
  assert.equal(await error("register", { ...reg("a@x.com", "Olena"), code: mailed === "000000" ? "111111" : "000000" }), "bad_code");
  assert.equal(await error("register", { ...reg("z@x.com", "Zed"), code: mailed }), "bad_code");
  const [status, a] = await call("register", "", { ...reg("A@x.com ", "Olena"), code: mailed });
  assert.equal(status, 200);
  assert.equal(a.me.email, "a@x.com");
  assert.equal(await error("register", reg("a@x.com", "Other")), "email_taken");
  assert.equal(await error("register", reg("b@x.com", "olena")), "nick_taken");
  assert.equal(await error("register", reg("nope", "Bo")), "bad_email");
  assert.equal(await error("register", reg("c@x.com", "Bo", "1")), "weak_password");
  const b = (await signUp("b@x.com", "Petro"))[1];
  assert.equal(await error("login", { email: "a@x.com", password: "wrong" }), "wrong_login");
  const again = (await call("login", "", { email: "a@x.com", password: "12345678" }))[1];
  assert.equal(again.me.gameKey, a.me.gameKey);
  assert.notEqual(b.me.gameKey, a.me.gameKey);

  // achievements and hours are per account and only grow
  await call("sync", a.token, { addSeconds: 60, achievements: { win: 1, kills_10: 4 } });
  const me = (await call("sync", a.token, { addSeconds: -5, achievements: { kills_10: 2, "BAD KEY": 9 } }))[1].me;
  assert.equal(me.seconds, 60);
  assert.deepEqual(me.achievements, { win: 1, kills_10: 4 });
  assert.deepEqual((await call("sync", b.token))[1].me.achievements, {});
  assert.equal((await call("sync", "stolen"))[0], 401);

  // the chosen character follows the account
  assert.equal((await call("sync", a.token, { look: "0001" }))[1].me.look, "0001");
  assert.equal((await call("sync", a.token, { look: "<x>" }))[1].me.look, "0001");
  assert.equal((await call("sync", b.token))[1].me.look, "");

  // friends and chat
  assert.equal((await call("chat", a.token, { id: b.me.id, text: "hi" }))[1].error, "not_friend");
  await call("friend", a.token, { nick: "petro" });
  assert.equal((await call("sync", b.token))[1].me.friends[0].state, "incoming");
  await call("friend", b.token, { nick: "Olena" });
  await call("chat", a.token, { id: b.me.id, text: "привіт" });
  assert.equal((await call("sync", b.token))[1].me.friends[0].unread, 1);
  const history = (await call("chat", b.token, { id: a.me.id }))[1].messages;
  assert.deepEqual(history.map((m: any) => [m.mine, m.text]), [[false, "привіт"]]);
  assert.equal((await call("sync", b.token))[1].me.friends[0].unread, 0);

  // reset: wrong code refused, right code changes the password and ends old sessions
  assert.equal(await error("reset", { email: "no@x.com" }), "no_account");
  await call("reset", "", { email: "a@x.com" });
  const code = sent.at(-1)!.split(/\s+/)[1];
  const wrong = (right: string) => right === "000000" ? "111111" : "000000";
  const newpass = (email: string, c: string) => ({ email, code: c, password: "new-password" });
  assert.equal(await error("newpass", newpass("a@x.com", wrong(code))), "bad_code");
  assert.equal((await call("newpass", "", newpass("a@x.com", code)))[0], 200);
  assert.equal((await call("sync", a.token))[0], 401);
  assert.equal(await error("login", { email: "a@x.com", password: "12345678" }), "wrong_login");
  assert.equal(await error("newpass", newpass("a@x.com", code)), "bad_code");
  await call("reset", "", { email: "b@x.com" });
  const good = sent.at(-1)!.split(/\s+/)[1];
  for (let i = 0; i < 5; i++) await call("newpass", "", newpass("b@x.com", wrong(good)));
  assert.equal(await error("newpass", newpass("b@x.com", good)), "bad_code");
  let last;
  for (let i = 0; i < 12; i++) last = await error("login", { email: "b@x.com", password: "x" });
  assert.equal(last, "too_many");
  await call("logout", b.token);
  assert.equal((await call("sync", b.token))[0], 401);
});

Deno.test("deleting an account erases it everywhere", async () => {
  const db = open();
  const sent: string[] = [];
  const mail: Mail = (_to, _subject, text) => (sent.push(text), Promise.resolve());
  const call = async (action: string, token = "", body: object = {}) =>
    await handle(db, action, body, token, "1.1.1.1", mail) as [number, any];
  const signUp = async (email: string, nick: string) => {
    const reg = { email, nick, password: "12345678" };
    await call("register", "", reg);
    return (await call("register", "", { ...reg, code: sent.at(-1)!.split(/\s+/)[1] }))[1];
  };
  const a = await signUp("a@x.com", "Olena"), b = await signUp("b@x.com", "Petro");
  await call("friend", a.token, { nick: "Petro" });
  await call("friend", b.token, { nick: "Olena" });
  await call("chat", a.token, { id: b.me.id, text: "hi" });
  await call("chat", b.token, { id: a.me.id, text: "hey" });

  assert.equal((await call("delete", a.token, { password: "wrong" }))[1].error, "wrong_login");
  assert.equal((await call("sync", a.token))[0], 200);
  assert.deepEqual(await call("delete", a.token, { password: "12345678" }), [200, { deleted: true }]);

  assert.equal((await call("sync", a.token))[0], 401);
  assert.equal((await call("login", "", { email: "a@x.com", password: "12345678" }))[1].error, "wrong_login");
  for (const table of ["na_users where email = 'a@x.com'", "na_messages", "na_friends"]) {
    assert.equal(Number((await db(`select count(*) as n from ${table}`))[0].n), 0, table);
  }
  assert.deepEqual((await call("sync", b.token))[1].me.friends, []);
  // the address and the nick are free again
  assert.ok((await signUp("a@x.com", "Olena")).token);
});

Deno.test("server list", async () => {
  const db = open();
  const good = { name: "x".repeat(99), address: "1.2.3.4:7777", players: 3, inMatch: false, protocol: 9, extra: 1 };
  assert.ok(await announce(db, good));
  assert.deepEqual(await servers(db), [{ name: "x".repeat(40), address: "1.2.3.4:7777", players: 3, inMatch: false, protocol: 9, official: false }]);
  const real = { ...good, address: "5.6.7.8:7777", name: "Home" };
  assert.ok(await announce(db, { ...real, token: "wrong" }, "secret"));
  assert.equal((await servers(db)).some((s) => s.official), false);
  assert.ok(await announce(db, { ...real, token: "secret" }, "secret"));
  assert.ok(await announce(db, { ...real, name: "Fake" }, "secret"));
  assert.deepEqual((await servers(db))[0], { name: "Home", address: "5.6.7.8:7777", players: 3, inMatch: false, protocol: 9, official: true });
  for (const junk of [undefined, [], {}, { name: 1 }, { ...good, players: "many" }]) assert.ok(!await announce(db, junk));
  await db("update na_servers set seen = 0");
  assert.deepEqual(await servers(db), []);
});
