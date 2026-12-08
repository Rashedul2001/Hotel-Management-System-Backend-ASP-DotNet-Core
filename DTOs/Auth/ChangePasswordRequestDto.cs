using System.ComponentModel.DataAnnotations;

namespace Hotel_Management_System_Backend_dotNet.DTOs.Auth
{
    public sealed class ChangePasswordRequestDto
    {
        public string? CurrentPassword { get; set; }

        [Required(ErrorMessage = "New password is required.")]
        [MinLength(6, ErrorMessage = "New password must be at least 6 characters long.")]
        public string NewPassword { get; set; } = string.Empty;

        public string? ConfirmPassword { get; set; }
    }
}
