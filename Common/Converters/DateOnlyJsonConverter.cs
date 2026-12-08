using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hotel_Management_System_Backend_dotNet.Common.Converters
{
    public class DateOnlyJsonConverter : JsonConverter<DateOnly>
    {
        private static readonly string[] Formats =
        [
            "dd/MM/yyyy",
            "dd-MM-yyyy",
            "yyyy-MM-dd",
            "yyyy/MM/dd"
        ];

        public override DateOnly Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var str = reader.GetString();
            if (string.IsNullOrWhiteSpace(str))
            {
                return default;
            }

            if (DateOnly.TryParseExact(str.Trim(), Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ||
                DateOnly.TryParse(str.Trim(), CultureInfo.InvariantCulture, out date))
            {
                return date;
            }

            throw new JsonException($"Unable to parse '{str}' as DateOnly. Allowed format is dd/MM/yyyy or yyyy-MM-dd.");
        }

        public override void Write(Utf8JsonWriter writer, DateOnly value, JsonSerializerOptions options)
        {
            writer.WriteStringValue(value.ToString("dd/MM/yyyy"));
        }
    }

    public class NullableDateOnlyJsonConverter : JsonConverter<DateOnly?>
    {
        private static readonly string[] Formats =
        [
            "dd/MM/yyyy",
            "dd-MM-yyyy",
            "yyyy-MM-dd",
            "yyyy/MM/dd"
        ];

        public override DateOnly? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var str = reader.GetString();
            if (string.IsNullOrWhiteSpace(str))
            {
                return null;
            }

            if (DateOnly.TryParseExact(str.Trim(), Formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ||
                DateOnly.TryParse(str.Trim(), CultureInfo.InvariantCulture, out date))
            {
                return date;
            }

            throw new JsonException($"Unable to parse '{str}' as DateOnly. Allowed format is dd/MM/yyyy or yyyy-MM-dd.");
        }

        public override void Write(Utf8JsonWriter writer, DateOnly? value, JsonSerializerOptions options)
        {
            if (value.HasValue)
            {
                writer.WriteStringValue(value.Value.ToString("dd/MM/yyyy"));
            }
            else
            {
                writer.WriteNullValue();
            }
        }
    }
}
