"""Turns docs/PRIVACY.md into the site's privacy.html: python3 tools/site_privacy.py ../nightartillery-releases/privacy.html"""
import html, re, sys
from pathlib import Path

def inline(s):
    s = html.escape(s, quote=False)
    s = re.sub(r"\*\*(.+?)\*\*", r"<b>\1</b>", s)
    return re.sub(r"`(.+?)`", r"<code>\1</code>", s)

out, block = [], []
def flush():
    if not block: return
    first = block[0]
    if first.startswith("|"):
        rows = [[inline(c.strip()) for c in l.strip("|").split("|")] for l in block if not re.match(r"^\|[-| ]+\|$", l)]
        cells = lambda r, t: "<tr>" + "".join(f"<{t}>{c}</{t}>" for c in r) + "</tr>"
        out.append('<div class="scroll"><table>' + cells(rows[0], "th") + "".join(cells(r, "td") for r in rows[1:]) + "</table></div>")
    elif first.startswith("- "):
        items = []
        for l in block:
            if l.startswith("- "): items.append(l[2:])
            else: items[-1] += " " + l.strip()
        out.append("<ul>" + "".join(f"<li>{inline(i)}</li>" for i in items) + "</ul>")
    elif first.startswith("> "):
        out.append("<blockquote>" + "<br>".join(inline(l[2:]) for l in block) + "</blockquote>")
    else:
        out.append(f"<p>{inline(' '.join(block))}</p>")
    block.clear()

for line in (Path(__file__).parents[1] / "docs/PRIVACY.md").read_text(encoding="utf-8").splitlines():
    kind = lambda l: "|" if l.startswith("|") else ">" if l.startswith(">") else "-" if l.startswith("- ") else "p"
    if m := re.match(r"(#+) (.+)", line):
        flush()
        text, n = m[2], len(m[1])
        out.append(f'<h{n}{" id=en" if text == "English" else ""}>{inline(text)}</h{n}>')
    elif line in ("", "---"): flush()
    else:
        if block and kind(line) != kind(block[0]) and not (block[0].startswith("- ") and line.startswith(" ")): flush()
        block.append(line)
flush()
Path(sys.argv[1]).write_text(f"""<!DOCTYPE html>
<html lang="uk">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width">
<title>Політика приватності · Нічна артилерія</title>
<link rel="stylesheet" href="style.css">
</head>
<body>
<header class="dark" style="padding:16px max(5vw,16px)"><nav class="in"><b><a href="./">Нічна артилерія</a></b><a href="#en">English</a></nav></header>
<main class="band"><div class="doc">
{chr(10).join(out)}
</div></main>
</body>
</html>
""", encoding="utf-8")
