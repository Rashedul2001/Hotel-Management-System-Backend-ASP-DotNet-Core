using System.ComponentModel.DataAnnotations;

namespace Hotel_Management_System_Backend_dotNet.DTOs.Room
{
	public class RoomQueryParameters
	{
		// Pagination
		private const int DefaultPageSize = 10;
		private const int MaxPageSize = 100;
		private int _pageSize = DefaultPageSize;
		private int _pageNumber = 1;

		public int PageNumber
		{
			get => _pageNumber;
			set => _pageNumber = Math.Max(1, value);
		}

		public int PageSize
		{
			get => _pageSize;
			set => _pageSize = Math.Clamp(value, 1, MaxPageSize);
		}

		private string? _checkInDate;
		private string? _checkOutDate;
		private DateOnly? _parsedCheckInDate;
		private DateOnly? _parsedCheckOutDate;

		public string? CheckInDate
		{
			get => _checkInDate;
			set
			{
				_checkInDate = value;
				_parsedCheckInDate = ParseDate(value);
			}
		}

		public string? CheckOutDate
		{
			get => _checkOutDate;
			set
			{
				_checkOutDate = value;
				_parsedCheckOutDate = ParseDate(value);
			}
		}

		// Aliases for checkIn and checkOut
		public string? CheckIn
		{
			get => CheckInDate;
			set => CheckInDate = value;
		}

		public string? CheckOut
		{
			get => CheckOutDate;
			set => CheckOutDate = value;
		}

		public DateOnly? ParsedCheckInDate => _parsedCheckInDate;
		public DateOnly? ParsedCheckOutDate => _parsedCheckOutDate;

		public string? SearchTerm { get; set; }

		// Filtering
		[Range(0, 50000, ErrorMessage = "MinPrice must be a whole number in BDT. Within the range of 0 to 50,000.")]
		public int? MinPrice { get; set; }

		[Range(0, 50000, ErrorMessage = "MaxPrice must be a whole number in BDT. Within the range of 0 to 50,000.")]
		public int? MaxPrice { get; set; }
		public int? MinCapacity { get; set; }
		public string Category { get; set; } = "All";
		public List<int>? AmenityIds { get; set; }

		// Sorting
		public string? SortBy { get; set; } 
		public bool IsAscending { get; set; } = true;
		public string? Status { get; set; }
		public bool? IsFeatured { get; set; }
		public bool? ExcludeUnavailable { get; set; }
		public bool? IncludeAll { get; set; }

		private static DateOnly? ParseDate(string? value)
		{
			if (string.IsNullOrWhiteSpace(value))
			{
				return null;
			}

			string unescaped = value.Trim();
			try
			{
				unescaped = Uri.UnescapeDataString(unescaped);
			}
			catch
			{
				// Ignore unescape failure and use trimmed value
			}

			string[] formats = ["dd/MM/yyyy", "d/M/yyyy", "dd-MM-yyyy", "d-M-yyyy", "yyyy-MM-dd", "yyyy/MM/dd"];
			if (DateOnly.TryParseExact(unescaped, formats, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date) ||
			    DateOnly.TryParse(unescaped, System.Globalization.CultureInfo.InvariantCulture, out date))
			{
				return date;
			}

			return null;
		}
	}
}