using System;
using System.Collections.Generic;
using Artillery.Core;
using Godot;

namespace NightArtillery.Client.Models;

/// <summary>One design for the lobby, editor and waving cloth. Cache only recent designs.</summary>
public static class FlagArt
{
    private static readonly Dictionary<(Color, BannerStyle, DyeStyle, DyeStyle, CrestStyle, DyeStyle), ImageTexture> Cache = new();
    private static readonly Color[] Palette = { default, new("fff1ce"), new("161731"), new("ffc442"),
        new("d42a46"), new("2854bf"), new("13bfba"), new("892e87"), new("257447") };

    public static ImageTexture Texture(Color team, PlayerLook look)
    {
        var key = (team, look.Banner, look.Field, look.Accent, look.Crest, look.Symbol);
        if (Cache.TryGetValue(key, out var texture)) return texture;
        Color Dye(DyeStyle dye, Color fallback) => dye == DyeStyle.Team ? fallback : Palette[(int)dye];
        var field = Dye(look.Field, team);
        var accent = Dye(look.Accent, team.Lightened(.62f));
        var symbol = Dye(look.Symbol, team);
        const int h = 128, w = h * 2;
        var pixels = new byte[w * h * 4];
        for (int j = 0; j < h; j++)
        for (int i = 0; i < w; i++)
        {
            float u = (i + .5f) / w, v = (j + .5f) / h;
            bool mark = look.Banner switch
            {
                BannerStyle.Stripe => Math.Abs(v - .5f) < .13f,
                BannerStyle.Cross => Math.Abs(v - .5f) < .11f || Math.Abs(u - .3f) < .06f,
                BannerStyle.Halves => v > .5f,
                BannerStyle.Diagonal => u + v > 1,
                BannerStyle.Border => u < .13f || u > .94f || v < .11f || v > .89f,
                BannerStyle.Stripes => (int)(v * 5) % 2 == 1,
                _ => false,
            };
            var color = mark ? accent : field;
            // Hoist binding and fine piping stay visible even on a matching field.
            if (u < .08f) color = u < .07f ? team : Palette[1];
            float x = (u - .49f) * 6, y = (v - .5f) * 3;
            if (Inside(look.Crest, x, y)) color = symbol;
            else if (look.Crest != CrestStyle.None && (Inside(look.Crest, x + .06f, y)
                || Inside(look.Crest, x - .06f, y) || Inside(look.Crest, x, y + .06f) || Inside(look.Crest, x, y - .06f)))
                color = symbol.Luminance > .5f ? Palette[2] : Palette[1];
            int k = (j * w + i) * 4;
            pixels[k] = (byte)color.R8;
            pixels[k + 1] = (byte)color.G8;
            pixels[k + 2] = (byte)color.B8;
            pixels[k + 3] = 255;
        }
        using var image = Image.CreateFromData(w, h, false, Image.Format.Rgba8, pixels);
        image.GenerateMipmaps();
        if (Cache.Count >= 48) Cache.Clear();
        return Cache[key] = ImageTexture.CreateFromImage(image);
    }

    private static bool Inside(CrestStyle crest, float x, float y)
    {
        float a = Math.Abs(x), b = Math.Abs(y);
        return crest switch
        {
            CrestStyle.Star => a + b * 2.8f < 1 || b + a * 2.8f < 1 || a + b < .66f,
            CrestStyle.Moon => x*x + y*y < .76f && (x-.36f)*(x-.36f) + (y+.22f)*(y+.22f) > .52f,
            CrestStyle.Peak => y < .58f && y > Math.Min(Math.Abs(x+.24f)*1.6f-.78f, Math.Abs(x-.48f)*1.7f-.35f),
            CrestStyle.Crown => y < .64f && a < .83f - .22f*y && y > Math.Min(a*1.65f-.8f, .8f-a*1.5f),
            CrestStyle.Bolt => y < 0 ? y > -.95f && x > -.64f-.84f*y && x < .09f-.51f*y
                : y < .95f && x < .64f-.84f*y && x > -.09f-.51f*y,
            _ => false,
        };
    }
}
