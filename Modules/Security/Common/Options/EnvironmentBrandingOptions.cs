namespace SmartHouse.Modules.Security.Common.Options;

public class EnvironmentBrandingOptions
{
    public string Title { get; set; } = "SmartHouse";
    public string TitleBgColor { get; set; } = "#7C3AED";
    public string TableBgColor { get; set; } = "#F8FAFC";
    public string ForeColor { get; set; } = "#ffffff";
    public string LinkColor { get; set; } = "#F9ac23";
    public string LogoBgColor { get; set; } = "#ffffff";
    public string ScrollBar { get; set; } = "#EB8C00";
    public string LogoUrl { get; set; } = "images/logo.png";
    public string LogoWidth { get; set; } = "auto";
    public string LogoHeight { get; set; } = "27px";
    public string ColorPalette { get; set; } = "#2aa139,#fcb72b,#01b4d2,#e86b59";
    public bool HasCompanies { get; set; }
    public string Links { get; set; } = "{}";
}