# Dedicated Night Artillery server in a container.
#
# The image holds the Linux server export, not the sources: export first, then build from the repository root.
#   godot --headless --path game --export-release "Linux Server" ../build/server/NightArtillery.x86_64
#   docker build -f server/Dockerfile -t night-artillery-server .
#   docker run -d --name na -p 7777:7777/udp --restart unless-stopped night-artillery-server
# The release workflow also attaches NightArtillery-server-linux.zip: unzip it into build/server instead of exporting.
# See docs/SERVER.md.

# Godot .NET exports carry their own .NET runtime; this base adds only the system libraries it needs (ICU, OpenSSL).
FROM mcr.microsoft.com/dotnet/runtime-deps:10.0

WORKDIR /app
COPY build/server/ /app/
RUN chmod +x /app/NightArtillery.x86_64 \
    && mkdir -p "/home/app/.local/share/godot/app_userdata/Night Artillery/logs" \
    && chown -R app:app /home/app/.local

# Godot keeps its user:// folder (logs) under the user's home; the image's "app" user has one
USER app

# Game traffic. LAN discovery (UDP 7778) is not needed on a server reached by address.
EXPOSE 7777/udp

ENTRYPOINT ["/app/NightArtillery.x86_64", "--headless", "--"]
# Override to change the room: --name "Room name" --fill 8 --map desert --time day --mode waves --public 203.0.113.5:7777
CMD ["--server", "--port", "7777", "--fill", "6"]
