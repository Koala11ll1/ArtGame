// Edge function "na": GET/POST .../na/servers and POST .../na/api/<action>. Mail needs the secrets SMTP_HOST,
// SMTP_USER, SMTP_PASS (and SMTP_FROM); the port must be 465, Supabase blocks 25 and 587.
import postgres from "npm:postgres@3.4.5";
import nodemailer from "npm:nodemailer@6.9.16";
import { announce, type Db, handle, type Mail, Refused, servers } from "./logic.ts";

const sql = postgres(Deno.env.get("SUPABASE_DB_URL")!, { prepare: false, max: 3 });
const db: Db = async (text, params = []) => await sql.unsafe(text, params as any[]);

const mail: Mail = async (to, subject, text) => {
  const host = Deno.env.get("SMTP_HOST"), user = Deno.env.get("SMTP_USER");
  if (!host) throw new Refused("mail_off");
  try {
    const transport = nodemailer.createTransport({
      host, port: 465, secure: true, auth: { user, pass: Deno.env.get("SMTP_PASS") },
    });
    await transport.sendMail({ from: Deno.env.get("SMTP_FROM") || user, to, subject, text });
  } catch (e) {
    console.error("mail failed:", e);
    throw new Refused("mail_failed");
  }
};

async function json(request: Request, most: number): Promise<unknown> {
  if (Number(request.headers.get("content-length") || 0) > most) return undefined;
  const text = await request.text();
  if (text.length > most) return undefined;
  try {
    return JSON.parse(text || "{}");
  } catch {
    return undefined;
  }
}

Deno.serve(async (request) => {
  const path = new URL(request.url).pathname;
  const action = /\/api\/([a-z]+)$/.exec(path)?.[1];
  if (request.method === "POST" && action) {
    const token = (request.headers.get("authorization") ?? "").replace(/^Bearer /, "");
    const ip = request.headers.get("cf-connecting-ip") ?? request.headers.get("x-forwarded-for")?.split(",")[0] ?? "";
    const [status, answer] = await handle(db, action, await json(request, action === "report" ? 90_000 : 8192), token, ip, mail);
    return Response.json(answer, { status });
  }
  if (request.method === "GET") return Response.json(path.endsWith("/servers") ? await servers(db) : []);
  const ok = request.method === "POST" && path.endsWith("/servers") && await announce(db, await json(request, 1024), Deno.env.get("NA_OFFICIAL_TOKEN") ?? "");
  return Response.json({ ok }, { status: ok ? 200 : 400 });
});
