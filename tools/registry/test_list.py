import json, list as registry

good = {"name": "x" * 99, "address": "1.2.3.4:7777", "players": 3, "inMatch": False, "protocol": 9, "extra": 1}
assert registry.add(json.dumps(good))
assert registry.alive() == [{"name": "x" * 40, "address": "1.2.3.4:7777", "players": 3, "inMatch": False, "protocol": 9}]
for junk in ("", "[]", "{}", '{"name":1}', json.dumps({**good, "players": "many"})):
    assert not registry.add(junk)
registry.servers["1.2.3.4:7777"] = (registry.servers["1.2.3.4:7777"][0], -1e9)
assert registry.alive() == []
print("ok")
