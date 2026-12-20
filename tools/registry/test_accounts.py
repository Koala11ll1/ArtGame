import accounts

accounts.open_db(":memory:")
sent = []
accounts.send_mail = lambda to, subject, text: sent.append((to, text))


def call(action, token="", ip="1.1.1.1", **body):
    return accounts.handle(action, body, token, ip)


status, a = call("register", email="A@x.com ", nick="Olena", password="12345678")
assert status == 200 and a["me"]["email"] == "a@x.com"
assert call("register", email="a@x.com", nick="Other", password="12345678") == (400, {"error": "email_taken"})
assert call("register", email="b@x.com", nick="olena", password="12345678")[1]["error"] == "nick_taken"
assert call("register", email="nope", nick="Bo", password="12345678")[1]["error"] == "bad_email"
assert call("register", email="c@x.com", nick="Bo", password="1")[1]["error"] == "weak_password"
_, b = call("register", email="b@x.com", nick="Petro", password="12345678")
assert call("login", email="a@x.com", password="wrong")[1]["error"] == "wrong_login"
_, again = call("login", email="a@x.com", password="12345678")
assert again["me"]["gameKey"] == a["me"]["gameKey"] != b["me"]["gameKey"]

# achievements and hours are per account and only grow
call("sync", a["token"], addSeconds=60, achievements={"win": 1, "kills_10": 4})
me = call("sync", a["token"], addSeconds=-5, achievements={"kills_10": 2, "BAD KEY": 9})[1]["me"]
assert me["seconds"] == 60 and me["achievements"] == {"win": 1, "kills_10": 4}
assert call("sync", b["token"])[1]["me"]["achievements"] == {}
assert call("sync", "stolen")[0] == 401

# the chosen character follows the account
assert call("sync", a["token"], look="0001")[1]["me"]["look"] == "0001"
assert call("sync", a["token"], look=None)[1]["me"]["look"] == "0001"
assert call("sync", a["token"], look="<x>")[1]["me"]["look"] == "0001"
assert call("sync", b["token"])[1]["me"]["look"] == ""

# friends and chat
assert call("chat", a["token"], id=b["me"]["id"], text="hi")[1]["error"] == "not_friend"
call("friend", a["token"], nick="petro")
assert call("sync", b["token"])[1]["me"]["friends"][0]["state"] == "incoming"
call("friend", b["token"], nick="Olena")
call("chat", a["token"], id=b["me"]["id"], text="привіт")
assert call("sync", b["token"])[1]["me"]["friends"][0]["unread"] == 1
history = call("chat", b["token"], id=a["me"]["id"])[1]["messages"]
assert [(m["mine"], m["text"]) for m in history] == [(False, "привіт")]
assert call("sync", b["token"])[1]["me"]["friends"][0]["unread"] == 0

# reset: wrong code refused, right code changes the password and ends old sessions
assert call("reset", email="no@x.com")[1]["error"] == "no_account"
call("reset", email="a@x.com")
code = sent[0][1].split()[1]
assert call("newpass", email="a@x.com", code="000000" if code != "000000" else "111111", password="new-password")[1]["error"] == "bad_code"
status, fresh = call("newpass", email="a@x.com", code=code, password="new-password")
assert status == 200 and call("sync", a["token"])[0] == 401
assert call("login", email="a@x.com", password="12345678")[1]["error"] == "wrong_login"
assert call("newpass", email="a@x.com", code=code, password="other-password")[1]["error"] == "bad_code"
call("reset", email="b@x.com")
good = sent[-1][1].split()[1]
for _ in range(5):
    call("newpass", email="b@x.com", code="000000" if good != "000000" else "111111", password="new-password")
assert call("newpass", email="b@x.com", code=good, password="new-password")[1]["error"] == "bad_code"
for _ in range(12):
    last = call("login", email="b@x.com", password="x")
assert last[1]["error"] == "too_many"
call("logout", b["token"])
assert call("sync", b["token"])[0] == 401
print("ok")
