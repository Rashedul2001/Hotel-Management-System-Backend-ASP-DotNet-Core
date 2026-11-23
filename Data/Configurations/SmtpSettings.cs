namespace Hotel_Management_System_Backend_dotNet.Data.Configurations
{
    public class SmtpSettings
    {
        public string Server { get; set; } = "smtp.gmail.com";
        public string? SmtpServer
        {
            get => Server;
            set { if (!string.IsNullOrWhiteSpace(value)) Server = value; }
        }
        public int Port { get; set; } = 587;
        public string SenderName { get; set; } = "Hotel Velora";
        public string SenderEmail { get; set; } = "concierge@hotelvelora.com";
        public string? Username { get; set; }
        public string? Password { get; set; }
        public bool EnableSsl { get; set; } = true;
    }
}
