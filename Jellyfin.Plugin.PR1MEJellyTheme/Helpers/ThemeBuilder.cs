using System.Globalization;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.PR1MEJellyTheme.Configuration;

namespace Jellyfin.Plugin.PR1MEJellyTheme.Helpers;

/// <summary>
/// Builds the stylesheet from the embedded module files plus the admin's settings.
/// Only modules that are switched on are included, so a disabled module costs nothing.
/// </summary>
public static partial class ThemeBuilder
{
    private const string DefaultAccent = "#C6F432";

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex HexColorRegex();

    public static string ReadResource(string fileName)
    {
        Assembly assembly = typeof(ThemeBuilder).Assembly;
        string name = $"{typeof(Plugin).Namespace}.Web.{fileName}";
        using Stream? stream = assembly.GetManifestResourceStream(name);
        if (stream is null)
        {
            return string.Empty;
        }

        using StreamReader reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    public static string BuildCss(PluginConfiguration config)
    {
        if (!config.Enabled)
        {
            return "/* PR1ME Jelly Theme is switched off in the plugin settings. */\n";
        }

        StringBuilder css = new StringBuilder();
        css.AppendLine("/* PR1ME Jelly Theme */");
        css.AppendLine(BuildVariables(config));

        if (config.ModuleTheme)
        {
            css.AppendLine(ReadResource("base.css"));
        }

        if (config.ModuleTopBar)
        {
            css.AppendLine(ReadResource("topbar.css"));
        }

        if (config.ModuleRows)
        {
            css.AppendLine(ReadResource("rows.css"));
        }

        if (config.ModuleDetails)
        {
            css.AppendLine(ReadResource("details.css"));
        }

        if (config.ModuleLogin)
        {
            css.AppendLine(BuildLoginVariables(config));
            css.AppendLine(ReadResource("login.css"));
        }

        return css.ToString();
    }

    public static string BuildScript(PluginConfiguration config)
    {
        if (!config.Enabled)
        {
            return "/* PR1ME Jelly Theme is switched off in the plugin settings. */\n";
        }

        return ReadResource("theme.js");
    }

    // Fine monochrome grain, tiled. It dithers the background so faint gradients do not show colour bands on big screens.
    private const string NoiseLayer =
        "url(\"data:image/svg+xml,%3Csvg xmlns='http://www.w3.org/2000/svg' width='220' height='220'%3E%3Cfilter id='n'%3E" +
        "%3CfeTurbulence type='fractalNoise' baseFrequency='.9' numOctaves='2' stitchTiles='stitch'/%3E" +
        "%3CfeColorMatrix type='matrix' values='0 0 0 0 1 0 0 0 0 1 0 0 0 0 1 0 0 0 1.2 -0.3'/%3E%3C/filter%3E" +
        "%3Crect width='100%25' height='100%25' filter='url(%23n)' opacity='.015'/%3E%3C/svg%3E\")";

    // Eased falloff (position %, share of full strength) so the glow has no visible edge.
    private static readonly (int Pos, double Share)[] GlowStops =
    {
        (0, 1.0), (10, 0.87), (20, 0.68), (30, 0.5), (40, 0.34), (50, 0.21), (60, 0.11), (70, 0.05), (80, 0.015), (100, 0.0)
    };

    public static string NormalizeAccent(string? value)
    {
        return NormalizeColor(value, DefaultAccent);
    }

    public static string NormalizeColor(string? value, string fallback)
    {
        string candidate = (value ?? string.Empty).Trim();
        return HexColorRegex().IsMatch(candidate) ? candidate.ToUpperInvariant() : fallback;
    }

    private static (int R, int G, int B) ParseHex(string hex)
    {
        return (
            int.Parse(hex.AsSpan(1, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            int.Parse(hex.AsSpan(3, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            int.Parse(hex.AsSpan(5, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
    }

    private static string BuildVariables(PluginConfiguration config)
    {
        string accent = NormalizeAccent(config.AccentColor);
        (int r, int g, int b) = ParseHex(accent);

        // Pick dark or light text for use on top of the accent colour (WCAG relative luminance).
        double luminance = (0.2126 * Linear(r)) + (0.7152 * Linear(g)) + (0.0722 * Linear(b));
        string onAccent = luminance > 0.38 ? "#0B0B0C" : "#FFFFFF";

        // Top glow: its own colour (or the accent) and strength.
        string glowHex = config.GlowFollowsAccent ? accent : NormalizeColor(config.GlowColor, "#6E8BFF");
        (int gr, int gg, int gb) = ParseHex(glowHex);
        int glowStrength = Math.Clamp(config.GlowStrength, 0, 30);
        double glowAlpha = glowStrength / 100.0;

        // Page background: glow, solid or gradient.
        string mode = (config.BackgroundMode ?? "glow").Trim().ToLowerInvariant();
        string baseHex = NormalizeColor(config.BackgroundColor, "#0B0B0C");
        string bgColor = baseHex;
        string bgImage = "none";
        string bgSize = "cover";
        string bgRepeat = "no-repeat";

        if (mode == "gradient")
        {
            string fromHex = NormalizeColor(config.GradientFrom, "#1A1D26");
            string toHex = NormalizeColor(config.GradientTo, "#0B0B0C");
            (int fr, int fg, int fb) = ParseHex(fromHex);
            (int tr, int tg, int tb) = ParseHex(toHex);
            int angle = Math.Clamp(config.GradientAngle, 0, 360);
            bgColor = $"#{(fr + tr) / 2:X2}{(fg + tg) / 2:X2}{(fb + tb) / 2:X2}";
            bgImage = $"{NoiseLayer}, linear-gradient({angle}deg, {fromHex} 0%, {toHex} 100%)";
            bgSize = "220px 220px, cover";
            bgRepeat = "repeat, no-repeat";
        }
        else if (mode != "solid" && glowStrength > 0)
        {
            string stops = string.Join(", ", GlowStops.Select(stop =>
                $"rgba({gr}, {gg}, {gb}, {(glowAlpha * stop.Share).ToString("0.####", CultureInfo.InvariantCulture)}) {stop.Pos}%"));
            bgImage = $"{NoiseLayer}, radial-gradient(ellipse 1300px 640px at 50% -10%, {stops})";
            bgSize = "220px 220px, cover";
            bgRepeat = "repeat, no-repeat";
        }

        (int br, int bg2, int bb) = ParseHex(bgColor);

        int blur = Math.Clamp(config.GlassBlur, 0, 40);
        int opacity = Math.Clamp(config.GlassOpacity, 4, 24);
        int radius = Math.Clamp(config.CornerRadius, 0, 28);
        string alpha = (opacity / 100.0).ToString("0.###", CultureInfo.InvariantCulture);

        StringBuilder sb = new StringBuilder();
        sb.AppendLine(":root {");
        sb.AppendLine($"  --pr1me-accent: {accent};");
        sb.AppendLine($"  --pr1me-accent-rgb: {r}, {g}, {b};");
        sb.AppendLine($"  --pr1me-accent-ch: {r} {g} {b};");
        sb.AppendLine($"  --pr1me-on-accent: {onAccent};");
        sb.AppendLine($"  --pr1me-glow-rgb: {gr}, {gg}, {gb};");
        sb.AppendLine($"  --pr1me-bg-color: {bgColor};");
        sb.AppendLine($"  --pr1me-bg-rgb: {br}, {bg2}, {bb};");
        sb.AppendLine($"  --pr1me-bg-image: {bgImage};");
        sb.AppendLine($"  --pr1me-bg-size: {bgSize};");
        sb.AppendLine($"  --pr1me-bg-repeat: {bgRepeat};");
        sb.AppendLine($"  --pr1me-blur: {blur}px;");
        sb.AppendLine($"  --pr1me-glass-alpha: {alpha};");
        sb.AppendLine($"  --pr1me-radius: {radius}px;");
        sb.AppendLine("}");
        return sb.ToString();
    }

    private static string BuildLoginVariables(PluginConfiguration config)
    {
        int dim = Math.Clamp(config.LoginDim, 0, 90);
        string dimValue = (dim / 100.0).ToString("0.##", CultureInfo.InvariantCulture);
        string url = SanitizeUrl(config.LoginBackgroundUrl);

        StringBuilder sb = new StringBuilder();
        sb.AppendLine(":root {");
        sb.AppendLine($"  --pr1me-login-dim: {dimValue};");
        sb.AppendLine(url.Length > 0
            ? $"  --pr1me-login-image: url(\"{url}\");"
            : "  --pr1me-login-image: none;");
        sb.AppendLine("}");
        return sb.ToString();
    }

    // Only plain http(s) or site-relative URLs, with anything that could break out of url("...") rejected.
    private static string SanitizeUrl(string? value)
    {
        string candidate = (value ?? string.Empty).Trim();
        if (candidate.Length == 0 || candidate.Length > 2048)
        {
            return string.Empty;
        }

        bool allowed = candidate.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || candidate.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || candidate.StartsWith('/');
        if (!allowed)
        {
            return string.Empty;
        }

        foreach (char c in candidate)
        {
            if (c == '"' || c == '\'' || c == '\\' || c == '(' || c == ')' || c == '<' || c == '>' || char.IsControl(c) || char.IsWhiteSpace(c))
            {
                return string.Empty;
            }
        }

        return candidate;
    }

    private static double Linear(int channel)
    {
        double c = channel / 255.0;
        return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }
}
