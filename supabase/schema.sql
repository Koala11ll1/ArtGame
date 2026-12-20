-- The game's data. Only the edge function "na" reads it (row level security on, no policies).
create table if not exists na_users (id bigint generated always as identity primary key, email text not null unique,
  nick text not null, nick_key text not null unique, salt text not null, hash text not null, game_key text not null,
  seconds bigint not null default 0, achievements text not null default '{}', seen double precision not null default 0,
  look text not null default '');
create table if not exists na_sessions (token text primary key, user_id bigint not null);
create table if not exists na_codes (email text primary key, code text not null, expires double precision not null, tries integer not null);
create table if not exists na_friends (a bigint not null, b bigint not null, accepted integer not null, primary key (a, b));
create table if not exists na_messages (id bigint generated always as identity primary key, sender bigint not null,
  receiver bigint not null, text text not null, at double precision not null, seen integer not null default 0);
create table if not exists na_attempts (key text not null, at double precision not null);
create table if not exists na_servers (address text primary key, name text not null, players integer not null,
  in_match integer not null, protocol integer not null, seen double precision not null);
create index if not exists na_attempts_key on na_attempts (key, at);
create index if not exists na_messages_pair on na_messages (sender, receiver, id);

alter table na_users enable row level security;
alter table na_sessions enable row level security;
alter table na_codes enable row level security;
alter table na_friends enable row level security;
alter table na_messages enable row level security;
alter table na_attempts enable row level security;
alter table na_servers enable row level security;
