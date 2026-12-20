# Supabase: server list and accounts

Project `fqvlnlgpoysgxmljdiqt`. Test before deploying: `deno test --allow-read supabase/`.

Deploy:
1. Apply `schema.sql` (MCP `apply_migration`, or paste it into SQL Editor and Run).
2. Deploy the edge function `na` (`functions/na/index.ts` and `logic.ts`) with **Verify JWT off**.
3. Edge Functions → Secrets: `SMTP_HOST`, `SMTP_USER`, `SMTP_PASS`, `SMTP_FROM` (port 465 only). The owner types these. Set them before deploying: registration and password reset both mail a code.
4. Check: `GET https://fqvlnlgpoysgxmljdiqt.supabase.co/functions/v1/na/servers` answers `[]`.

Registered players: Table Editor → `na_users`.
