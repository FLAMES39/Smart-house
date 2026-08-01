namespace SmartHouse.Modules.Security.Authentication.Dtos
{
    public class TopBarNotificationItem
    {
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public int Count { get; set; }
        public string IconCss { get; set; } = "fa-solid fa-bell";
    }
}
