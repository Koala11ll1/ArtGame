"""Accounts, password reset by mail, achievements and hours, friends and chat. SQLite in DATA_DIR."""
import hashlib, hmac, json, os, re, secrets, smtplib, sqlite3, ssl, threading, time
from email.message import EmailMessage

db = None
lock = threading.Lock()
attempts = {}  # (what, who) -> times of recent tries
EMAIL = re.compile(r"^[^@\s]{1,64}@[^@\s]{1,190}\.[^@\s]{2,}$")
ONLINE, CODE_LIFE, MAX_ACCOUNTS, HISTORY = 45, 900, 10000, 100


class Refused(Exception):
    """An answer the game shows to the player; the text is a key it translates."""


def open_db(path):
    global db
    db = sqlite3.connect(path, check_same_thread=False)
    db.row_factory = sqlite3.Row
    db.executescript("""
        CREATE TABLE IF NOT EXISTS users(id INTEGER PRIMARY KEY, email TEXT UNIQUE, nick TEXT, nick_key TEXT UNIQUE,
            salt BLOB, hash BLOB, game_key INTEGER, seconds INTEGER DEFAULT 0, achievements TEXT DEFAULT '{}', seen REAL DEFAULT 0);
        CREATE TABLE IF NOT EXISTS sessions(token TEXT PRIMARY KEY, user INTEGER);
        CREATE TABLE IF NOT EXISTS codes(email TEXT PRIMARY KEY, code TEXT, expires REAL, tries INTEGER);
        CREATE TABLE IF NOT EXISTS friends(a INTEGER, b INTEGER, accepted INTEGER, PRIMARY KEY(a, b));
        CREATE TABLE IF NOT EXISTS messages(id INTEGER PRIMARY KEY, sender INTEGER, receiver INTEGER, text TEXT, at REAL, seen INTEGER DEFAULT 0);
    """)
    if "look" not in [c[1] for c in db.execute("PRAGMA table_info(users)")]:  # a database from before characters
        db.execute("ALTER TABLE users ADD COLUMN look TEXT DEFAULT ''")


def limit(what, who, most, window):
    now = time.time()
    recent = [t for t in attempts.get((what, who), []) if now - t < window]
    if len(recent) >= most:
        raise Refused("too_many")
    attempts[(what, who)] = recent + [now]
    if len(attempts) > 50000:
        attempts.clear()


def scrypt(password, salt):
    return hashlib.scrypt(password.encode(), salt=salt, n=2**14, r=8, p=1)


def sha(token):
    return hashlib.sha256(token.encode()).hexdigest()


def text_of(body, name, most=200):
    value = body.get(name)
    if not isinstance(value, str) or len(value) > most:
        raise Refused("bad_request")
    return value


def new_password(body):
    password = text_of(body, "password")
    if len(password) < 8:
        raise Refused("weak_password")
    return password


def sign_in(user_id):
    token = secrets.token_urlsafe(32)
    db.execute("INSERT INTO sessions VALUES(?,?)", (sha(token), user_id))
    return {"token": token, "me": profile(user_id)}


def profile(user_id):
    u = db.execute("SELECT * FROM users WHERE id=?", (user_id,)).fetchone()
    now = time.time()
    friends = []
    for f in db.execute("""SELECT u.id, u.nick, u.seen, u.seconds, f.accepted, f.a FROM friends f
                           JOIN users u ON u.id = CASE WHEN f.a=? THEN f.b ELSE f.a END
                           WHERE f.a=? OR f.b=? ORDER BY u.nick_key""", (user_id,) * 3):
        unread = db.execute("SELECT COUNT(*) FROM messages WHERE sender=? AND receiver=? AND seen=0", (f["id"], user_id)).fetchone()[0]
        # accepted friends; "incoming" waits for my answer, "outgoing" for theirs
        state = "friend" if f["accepted"] else "outgoing" if f["a"] == user_id else "incoming"
        friends.append({"id": f["id"], "nick": f["nick"], "state": state, "unread": unread,
                        "online": state == "friend" and now - f["seen"] < ONLINE,
                        "seconds": f["seconds"] if state == "friend" else 0})
    return {"id": u["id"], "nick": u["nick"], "email": u["email"], "gameKey": str(u["game_key"]), "seconds": u["seconds"],
            "achievements": json.loads(u["achievements"]), "friends": friends, "look": u["look"]}


def register(body, ip):
    email = text_of(body, "email").strip().lower()
    nick = " ".join(text_of(body, "nick").split())
    password = new_password(body)
    if not EMAIL.match(email):
        raise Refused("bad_email")
    if not 2 <= len(nick) <= 16 or not nick.isprintable():
        raise Refused("bad_nick")
    limit("register", ip, 10, 3600)
    if db.execute("SELECT 1 FROM users WHERE email=?", (email,)).fetchone():
        raise Refused("email_taken")
    if db.execute("SELECT 1 FROM users WHERE nick_key=?", (nick.casefold(),)).fetchone():
        raise Refused("nick_taken")
    if db.execute("SELECT COUNT(*) FROM users").fetchone()[0] >= MAX_ACCOUNTS:
        raise Refused("too_many")
    salt = secrets.token_bytes(16)
    cur = db.execute("INSERT INTO users(email,nick,nick_key,salt,hash,game_key) VALUES(?,?,?,?,?,?)",
                     (email, nick, nick.casefold(), salt, scrypt(password, salt), secrets.randbits(62) + 1))
    return sign_in(cur.lastrowid)


def login(body, ip):
    email = text_of(body, "email").strip().lower()
    password = text_of(body, "password")
    limit("login", email, 10, 900)
    limit("login_ip", ip, 40, 900)
    u = db.execute("SELECT * FROM users WHERE email=?", (email,)).fetchone()
    if u is None or not hmac.compare_digest(u["hash"], scrypt(password, u["salt"])):
        raise Refused("wrong_login")
    return sign_in(u["id"])


def send_mail(to, subject, text):
    host = os.environ.get("SMTP_HOST")
    if not host:
        raise Refused("mail_off")
    port = int(os.environ.get("SMTP_PORT", 465))
    mail = EmailMessage()
    mail["From"] = os.environ.get("SMTP_FROM") or os.environ.get("SMTP_USER", "")
    mail["To"], mail["Subject"] = to, subject
    mail.set_content(text)
    context = ssl.create_default_context()
    try:
        with (smtplib.SMTP_SSL(host, port, timeout=15, context=context) if port == 465 else smtplib.SMTP(host, port, timeout=15)) as s:
            if port != 465:
                s.starttls(context=context)
            if os.environ.get("SMTP_USER"):
                s.login(os.environ["SMTP_USER"], os.environ.get("SMTP_PASS", ""))
            s.send_message(mail)
    except (OSError, smtplib.SMTPException) as e:
        print("mail failed:", type(e).__name__, e)
        raise Refused("mail_failed")


def reset_request(body, ip):
    email = text_of(body, "email").strip().lower()
    limit("reset", email, 3, 900)
    limit("reset_ip", ip, 10, 900)
    if not db.execute("SELECT 1 FROM users WHERE email=?", (email,)).fetchone():
        raise Refused("no_account")
    code = f"{secrets.randbelow(10**6):06d}"
    send_mail(email, "Нічна артилерія: код для нового пароля",
              f"Код: {code}\n\nВін діє 15 хвилин. Якщо ти не просив міняти пароль, нічого не роби.")
    db.execute("INSERT OR REPLACE INTO codes VALUES(?,?,?,0)", (email, sha(code), time.time() + CODE_LIFE))
    return {}


def reset_confirm(body, ip):
    email = text_of(body, "email").strip().lower()
    code = text_of(body, "code", 10).strip()
    password = new_password(body)
    limit("confirm_ip", ip, 30, 900)
    row = db.execute("SELECT * FROM codes WHERE email=?", (email,)).fetchone()
    if row is None or row["expires"] < time.time() or row["tries"] >= 5:
        raise Refused("bad_code")
    if not hmac.compare_digest(row["code"], sha(code)):
        db.execute("UPDATE codes SET tries=tries+1 WHERE email=?", (email,))
        db.commit()  # the refusal below would roll the count back
        raise Refused("bad_code")
    user_id = db.execute("SELECT id FROM users WHERE email=?", (email,)).fetchone()["id"]
    salt = secrets.token_bytes(16)
    db.execute("UPDATE users SET salt=?, hash=? WHERE id=?", (salt, scrypt(password, salt), user_id))
    db.execute("DELETE FROM codes WHERE email=?", (email,))
    db.execute("DELETE FROM sessions WHERE user=?", (user_id,))  # whoever knew the old password is out
    return sign_in(user_id)


def sync(user_id, body):
    """Hours and achievement progress only grow. shortcut: the game reports them itself, so a modified game can lie."""
    u = db.execute("SELECT * FROM users WHERE id=?", (user_id,)).fetchone()
    add = body.get("addSeconds", 0)
    add = max(0, min(add, 86400)) if isinstance(add, int) else 0
    mine = json.loads(u["achievements"])
    theirs = body.get("achievements") or {}
    if not isinstance(theirs, dict):
        raise Refused("bad_request")
    for key, value in list(theirs.items())[:100]:
        if re.fullmatch(r"[a-z0-9_]{1,32}", key) and isinstance(value, (int, float)) and 0 < value < 1e9:
            mine[key] = max(mine.get(key, 0), value)
    look = body.get("look")
    if isinstance(look, str) and re.fullmatch(r"[0-9A-F]{2,32}", look):
        db.execute("UPDATE users SET look=? WHERE id=?", (look, user_id))
    db.execute("UPDATE users SET seconds=seconds+?, achievements=?, seen=? WHERE id=?",
               (add, json.dumps(dict(list(mine.items())[:100])), time.time(), user_id))
    return {"me": profile(user_id)}


def befriend(user_id, body):
    """Asks by nick; asking someone who already asked me accepts."""
    nick = " ".join(text_of(body, "nick").split()).casefold()
    other = db.execute("SELECT id FROM users WHERE nick_key=?", (nick,)).fetchone()
    if other is None:
        raise Refused("no_such_nick")
    other = other["id"]
    if other == user_id:
        raise Refused("bad_request")
    limit("friend", user_id, 30, 600)
    if db.execute("UPDATE friends SET accepted=1 WHERE a=? AND b=?", (other, user_id)).rowcount == 0:
        db.execute("INSERT OR IGNORE INTO friends VALUES(?,?,0)", (user_id, other))
    return {"me": profile(user_id)}


def unfriend(user_id, body):
    other = body.get("id")
    db.execute("DELETE FROM friends WHERE (a=? AND b=?) OR (a=? AND b=?)", (user_id, other, other, user_id))
    return {"me": profile(user_id)}


def friend_of(user_id, body):
    other = body.get("id")
    if not db.execute("SELECT 1 FROM friends WHERE accepted=1 AND ((a=? AND b=?) OR (a=? AND b=?))",
                      (user_id, other, other, user_id)).fetchone():
        raise Refused("not_friend")
    return other


def chat(user_id, body):
    """Sends the text when there is one; always answers with the last messages of the two."""
    other = friend_of(user_id, body)
    if body.get("text"):
        line = text_of(body, "text", 500).strip()
        limit("chat", user_id, 30, 30)
        if line:
            db.execute("INSERT INTO messages(sender,receiver,text,at) VALUES(?,?,?,?)", (user_id, other, line[:200], time.time()))
    db.execute("UPDATE messages SET seen=1 WHERE sender=? AND receiver=?", (other, user_id))
    rows = db.execute("""SELECT sender, text, at FROM messages WHERE (sender=? AND receiver=?) OR (sender=? AND receiver=?)
                         ORDER BY id DESC LIMIT ?""", (user_id, other, other, user_id, HISTORY)).fetchall()
    return {"messages": [{"mine": r["sender"] == user_id, "text": r["text"], "at": int(r["at"])} for r in reversed(rows)]}


def logout(user_id, body):
    db.execute("DELETE FROM sessions WHERE token=?", (body["_token"],))
    return {}


OPEN = {"register": register, "login": login, "reset": reset_request, "newpass": reset_confirm}
SIGNED = {"sync": sync, "friend": befriend, "unfriend": unfriend, "chat": chat, "logout": logout}


def handle(action, body, token, ip):
    """(status, answer) for POST /api/<action>."""
    try:
        if not isinstance(body, dict):
            raise Refused("bad_request")
        with lock, db:
            if action in OPEN:
                return 200, OPEN[action](body, ip)
            if action in SIGNED:
                row = db.execute("SELECT user FROM sessions WHERE token=?", (sha(token),)).fetchone()
                if row is None:
                    return 401, {"error": "signed_out"}
                return 200, SIGNED[action](row["user"], {**body, "_token": sha(token)})
        return 404, {"error": "bad_request"}
    except Refused as e:
        return 400, {"error": str(e)}
    except (sqlite3.Error, TypeError, ValueError, OverflowError) as e:
        print("request failed:", type(e).__name__, e)
        return 400, {"error": "bad_request"}
