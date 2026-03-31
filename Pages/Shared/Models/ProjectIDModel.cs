namespace SmartHouse.Pages.Shared.Models
{
    public class ProjectIDModel
    {
        public string? ProjectID { get; set; }
        public string? ProjectName { get; set; }

        // Parse ID to numeric value, handle null or invalid cases
        public int ProjectIDNumeric
        {
            get
            {
                if (!string.IsNullOrEmpty(ProjectID) && int.TryParse(ProjectID, out int projectid))
                {
                    return projectid;
                }
                return 0; // Default value if ID is null or invalid
            }
        }
    }

}

