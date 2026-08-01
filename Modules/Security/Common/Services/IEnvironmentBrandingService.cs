namespace SmartHouse.Modules.Security.Common.Services;

public interface IEnvironmentBrandingService
{
    string Title { get; }
    string TitleBgColor { get; }
    string TableBgColor { get; }
    string ForeColor { get; }
    string LinkColor { get; }
    string LogoBgColor { get; }
    string ScrollBar { get; }
    string LogoUrl { get; }
    string LogoWidth { get; }
    string LogoHeight { get; }
    string ColorPalette { get; }
    bool HasCompanies { get; }
    string Links { get; }

    string GetCssVariables();
}