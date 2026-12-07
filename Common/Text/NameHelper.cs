namespace Hotel_Management_System_Backend_dotNet.Common.Text;

public static class NameHelper
{
    public static (string FirstName, string LastName) SplitFullName(string? fullName)
    {
        var parts = (fullName ?? string.Empty).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return ("Staff", string.Empty);
        if (parts.Length == 1) return (parts[0], string.Empty);
        return (parts[0], string.Join(" ", parts.Skip(1)));
    }
}
