#!/usr/bin/env bash
# Makes the release signing key pair (ECDSA P-256). Run once, on your own computer (Git Bash on Windows has openssl).
#   bash tools/release/make_signing_key.sh
# Then:
#   1. The PRIVATE key (night-artillery-signing.key) goes into GitHub: Settings → Secrets and variables → Actions →
#      New repository secret, name RELEASE_SIGNING_KEY, value = the whole file. Keep a copy offline (password manager).
#      Never commit it, never send it to anyone: whoever has it can push an update to every player.
#   2. The PUBLIC key printed below goes into src/Artillery.Core/Update.cs as PublicKey (a raw string literal).
#   3. From the next tagged release the zip is signed, and the game installs only signed updates.
# Players on an older version update once more unchecked, then every later update is checked.
set -euo pipefail
key=night-artillery-signing.key
if [ -e "$key" ]; then echo "$key already exists; not overwriting it." >&2; exit 1; fi
umask 077
openssl ecparam -name prime256v1 -genkey -noout -out "$key"
echo "Private key: $(pwd)/$key  → GitHub secret RELEASE_SIGNING_KEY, then move it out of the repository folder."
echo
echo "Public key for Update.PublicKey:"
openssl ec -in "$key" -pubout 2>/dev/null
