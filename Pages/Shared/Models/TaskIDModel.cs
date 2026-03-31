namespace SmartHouse.Pages.Shared.Models
{
	public class TaskIDModel
	{
		public string? ID { get; set; }
		public string? Name { get; set; }
		public string? ParentID { get; set; }

		// Concatenate TaskID with "FS" for the dropdown value, handle null or empty ID
		public string IDWithFS => !string.IsNullOrEmpty(ID) ? $"{ID}FS" : "";

		// Parse ID to numeric value, handle null or invalid cases
		public int TaskIDNumeric
		{
			get
			{
				if (!string.IsNullOrEmpty(ID) && int.TryParse(ID, out int id))
				{
					return id;
				}
				return 0; // Default value if ID is null or invalid
			}
		}
	}

}

