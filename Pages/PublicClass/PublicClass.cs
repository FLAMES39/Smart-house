namespace SmartHouse.Pages.PublicClass
{
    public class PublicClass
    {
        private DateTime ProjectStart = new DateTime(2026, 01, 01);
        private DateTime ProjectEnd = new DateTime(2026, 12, 31);
		private Double Timeworkaday=8.0;
		private String SelectedProjectcode = "1";

		public DateTime GetProjectStart()
        {
            return ProjectStart;
        }

        public DateTime GetProjectEnd()
        {
            return ProjectEnd;
        }
		public Double GetTimeworkaday()
		{
			return Timeworkaday;
		}
		public String GetSelectedProjectcode()
		{
			return SelectedProjectcode;
		}
	}
}
