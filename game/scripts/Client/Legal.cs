using System.Text;
using System.Text.RegularExpressions;
using Godot;

namespace NightArtillery.Client;

/// <summary>Credits and the privacy policy: where they live and how the game shows them.</summary>
public static class Legal
{
    /// <summary>The privacy policy (docs/PRIVACY.md). Change it here if the policy moves to its own site.</summary>
    public const string PrivacyUrl = "https://github.com/Koala11ll1/ArtGame/blob/claude/optimistic-faraday-j213kq/docs/PRIVACY.md";

    /// <summary>game/CREDITS.md, exported with the game (include_filter in export_presets.cfg).</summary>
    private const string CreditsPath = "res://CREDITS.md";

    /// <summary>The credits as BBCode for a RichTextLabel: headings, links, and the engine's own licence notice.</summary>
    public static string CreditsBbCode()
    {
        var text = FileAccess.FileExists(CreditsPath) ? FileAccess.GetFileAsString(CreditsPath) : "";
        var sb = new StringBuilder();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.StartsWith("# ")) continue; // the panel has its own title
            if (line.StartsWith("## "))
            {
                sb.Append("\n[color=#e8b25a][b]").Append(Escape(line[3..])).Append("[/b][/color]\n");
                continue;
            }
            sb.Append(Links(Escape(line))).Append('\n');
        }
        sb.Append("\n[color=#e8b25a][b]Godot Engine[/b][/color]\n").Append(Escape(Engine.GetLicenseText())).Append('\n');
        return sb.ToString();
    }

    private static string Escape(string s) => s.Replace("[", "[lb]");

    // [text](url) and bare http(s) addresses become clickable
    private static string Links(string s)
    {
        s = Regex.Replace(s, @"\[lb\]([^\]]*)\]\((https?://[^)\s]+)\)", "[url=$2]$1[/url]");
        return Regex.Replace(s, @"(?<![=\]])\b(https?://[^\s)\[]+)", "[url]$1[/url]");
    }
}
