using Microsoft.Extensions.Configuration;
using System.Text;

namespace SmartHouse.Modules.Security.Common.Services;

public sealed class EnvironmentBrandingService : IEnvironmentBrandingService
{
    private readonly IConfiguration _configuration;

    public EnvironmentBrandingService(IConfiguration configuration)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
    }

    public string Title => GetValue("Title", "SmartHouse");

    public string TitleBgColor => GetValue("TitleBgColor", "#7C3AED");

    public string TableBgColor => GetValue("TableBgColor", "#F8FAFC");

    public string ForeColor => GetValue("ForeColor", "#ffffff");

    public string LinkColor => GetValue("LinkColor", "#F9AC23");

    public string LogoBgColor => GetValue("LogoBgColor", "#ffffff");

    public string ScrollBar => GetValue("ScrollBar", "#EB8C00");

    public string LogoUrl => GetValue("LogoUrl", "images/logo.png");

    public string LogoWidth => GetValue("LogoWidth", "auto");

    public string LogoHeight => GetValue("LogoHeight", "27px");

    public string ColorPalette => GetValue("ColorPalette", "#2aa139,#fcb72b,#01b4d2,#e86b59");

    public bool HasCompanies => bool.TryParse(GetValue("HasCompanies", "false"), out var value) && value;

    public string Links => GetValue("Links", "{}");


    public string GetCssVariables()
    {
        var css = new StringBuilder();

        css.AppendLine(":root {");
        css.AppendLine($"    --sh-title-bg-color: {TitleBgColor};");
        css.AppendLine($"    --sh-table-bg-color: {TableBgColor};");
        css.AppendLine($"    --sh-fore-color: {ForeColor};");
        css.AppendLine($"    --sh-link-color: {LinkColor};");
        css.AppendLine($"    --sh-logo-bg-color: {LogoBgColor};");
        css.AppendLine($"    --sh-scrollbar-color: {ScrollBar};");
        css.AppendLine($"    --sh-logo-width: {LogoWidth};");
        css.AppendLine($"    --sh-logo-height: {LogoHeight};");
        css.AppendLine("}");

        return css.ToString();
    }
    private string GetValue(string key, string fallback)
    {
        var value = _configuration[key];

        return string.IsNullOrWhiteSpace(value)
            ? fallback
            : value.Trim().Trim('"');
    }
}