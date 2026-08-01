namespace SmartHouse.Pages.Project_Notification.Dtos
{
    public class NotificationMessageSendResult
    {
        public bool Succeeded { get; set; }
        public string Message { get; set; } = string.Empty;
        public string? MessageId { get; set; }
        public string? ConversationId { get; set; }
        public static NotificationMessageSendResult Success(string messageId, string conversationId)
        {
            return new NotificationMessageSendResult
            {
                Succeeded = true,
                Message = "Message saved successfully.",
                MessageId = messageId,
                ConversationId = conversationId
            };
        }

        public static NotificationMessageSendResult Failed(string message)
        {
            return new NotificationMessageSendResult
            {
                Succeeded = false,
                Message = message
            };
        }
    }
}
