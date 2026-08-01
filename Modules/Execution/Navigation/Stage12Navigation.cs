using SmartHouse.Modules.Execution.Constants;

namespace SmartHouse.Modules.Execution.Navigation;

public sealed record Stage12NavigationItem(
    string Text,
    string Route,
    string IconCss,
    int Order,
    bool RequiresApprove = false);

public static class Stage12Navigation
{
    public static IReadOnlyList<Stage12NavigationItem> Items { get; } =
    [
        new("Execution Command Center", Stage12Constants.Routes.Execution, "e-icons e-play", 1200),
        new("Completion Verification", Stage12Constants.Routes.Verification, "e-icons e-circle-check", 1210, true),
        new("Task Reopen", Stage12Constants.Routes.Reopen, "e-icons e-undo", 1220),
        new("Execution Intelligence", Stage12Constants.Routes.Intelligence, "e-icons e-chart", 1230),
        new("Model Governance", Stage12Constants.Routes.ModelGovernance, "e-icons e-settings", 1240, true),
        new("Execution Operations", Stage12Constants.Routes.Operations, "e-icons e-shield", 1250, true)
    ];
}
