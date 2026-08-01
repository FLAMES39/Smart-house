using SmartHouse.Pages.Projectinitialization.Resources.Models;

namespace SmartHouse.Pages.Projectinitialization.Resources.State
{
    public class ResourceOnboardingState
    {
        public ResourceOnboardingProfile Profile { get; set; } = new();

        public HashSet<string> ExpandedSections { get; set; } = new()
        {
            "BasicInfo",
            "Emergency"
        };

        public Dictionary<string, bool> SectionValidated { get; set; } = new()
        {
            ["BasicInfo"] = false,
            ["Emergency"] = false,
            ["Kin"] = false,
            ["Education"] = false,
            ["Benevolence"] = false,
            ["Statutory"] = false
        };

        public Dictionary<string, Dictionary<string, string>> SectionErrors { get; set; } = new()
        {
            ["BasicInfo"] = new(),
            ["Emergency"] = new(),
            ["Kin"] = new(),
            ["Education"] = new(),
            ["Benevolence"] = new(),
            ["Statutory"] = new()
        };
    }
}
