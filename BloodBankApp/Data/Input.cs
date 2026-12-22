using System.Globalization;
using System.Text.RegularExpressions;

namespace BloodBankApp.Data;


public class Input
{
    private readonly Dictionary<string, JsonElement> _values = new(StringComparer.OrdinalIgnoreCase);

    public Input(JsonElement body)
    {
        if (body.ValueKind == JsonValueKind.Object)
            foreach (var p in body.EnumerateObject()) _values[p.Name] = p.Value;
    }

    private string? Raw(string key)
    {
        if (!_values.TryGetValue(key, out var v)) return null;
        return v.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.String => v.GetString(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            _ => v.GetRawText()
        };
    }

    private static readonly Dictionary<string, string> Labels = new(StringComparer.OrdinalIgnoreCase)
    {
        ["f_name"] = "First name", ["m_name"] = "Middle name", ["l_name"] = "Last name",
        ["bloodbank_id"] = "Blood bank", ["bank_id"] = "Blood bank", ["zip_code"] = "Zip code"
    };

    private static string Label(string key)
    {
        if (Labels.TryGetValue(key, out var nice)) return nice;
        var s = key.Replace('_', ' ');
        return char.ToUpper(s[0]) + s.Substring(1);
    }
    private static ApiException Bad(string msg) => new(400, msg);

    public string Str(string key, int max = 100)
    {
        var s = Raw(key)?.Trim();
        if (string.IsNullOrEmpty(s)) throw Bad($"{Label(key)} is required.");
        if (s.Length > max) throw Bad($"{Label(key)} must be at most {max} characters.");
        return s;
    }

    public string? OptStr(string key, int max = 255) =>
        string.IsNullOrWhiteSpace(Raw(key)) ? null : Str(key, max);

    public string PersonName(string key)
    {
        var s = Str(key, 50);
        if (!Regex.IsMatch(s, @"^[\p{L} .'-]+$")) throw Bad($"{Label(key)} may contain letters only.");
        return s;
    }

    public string Email(string key)
    {
        var s = Str(key, 100);
        if (!Regex.IsMatch(s, @"^[^@\s]+@[^@\s]+\.[^@\s]+$")) throw Bad("Please enter a valid email address.");
        return s;
    }

    public int Int(string key, int min = int.MinValue, int max = int.MaxValue)
    {
        if (!int.TryParse(Raw(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
            throw Bad($"{Label(key)} must be a whole number.");
        if (n < min || n > max) throw Bad($"{Label(key)} must be between {min} and {max}.");
        return n;
    }

    public int? OptInt(string key) => string.IsNullOrWhiteSpace(Raw(key)) ? null : Int(key);

    public decimal Dec(string key, decimal min, decimal max)
    {
        if (!decimal.TryParse(Raw(key), NumberStyles.Number, CultureInfo.InvariantCulture, out var n))
            throw Bad($"{Label(key)} must be a number.");
        if (n < min || n > max) throw Bad($"{Label(key)} must be between {min} and {max}.");
        return n;
    }

    public DateTime Date(string key)
    {
        if (!DateTime.TryParseExact(Raw(key), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d))
            throw Bad($"{Label(key)} must be a valid date.");
        return d;
    }

    public TimeSpan Time(string key)
    {
        var s = Raw(key);
        if (!TimeSpan.TryParseExact(s, new[] { @"hh\:mm", @"hh\:mm\:ss" }, CultureInfo.InvariantCulture, out var t))
            throw Bad($"{Label(key)} must be a valid time (HH:mm).");
        return t;
    }

    public string OneOf(string key, params string[] allowed)
    {
        var s = Raw(key)?.Trim();
        var match = allowed.FirstOrDefault(a => string.Equals(a, s, StringComparison.OrdinalIgnoreCase));
        return match ?? throw Bad($"{Label(key)} must be one of: {string.Join(", ", allowed)}.");
    }

    public List<string> Phones(string key, bool required = false)
    {
        var list = SplitList(key);
        if (required && list.Count == 0) throw Bad("At least one phone number is required.");
        if (list.Count > 5) throw Bad("At most 5 phone numbers are allowed.");
        foreach (var p in list)
            if (!Regex.IsMatch(p, @"^[0-9+\-\s]{7,20}$")) throw Bad($"'{p}' is not a valid phone number.");
        return list;
    }

    public List<string> WorkingDays(string key)
    {
        var all = new[] { "Sat", "Sun", "Mon", "Tue", "Wed", "Thu", "Fri" };
        return SplitList(key)
            .Select(d => all.FirstOrDefault(a => a.Equals(d, StringComparison.OrdinalIgnoreCase))
                         ?? throw Bad($"'{d}' is not a valid day (use Sat, Sun, Mon, Tue, Wed, Thu, Fri)."))
            .Distinct().ToList();
    }

    public List<string> TextList(string key, int max = 150) =>
        (Raw(key) ?? "").Split(new[] { ';', '\n' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim()).Where(x => x.Length > 0).Distinct()
            .Select(x => x.Length <= max ? x : throw Bad($"Each {Label(key)} entry must be at most {max} characters.")).ToList();

    private List<string> SplitList(string key)
    {
        if (_values.TryGetValue(key, out var v) && v.ValueKind == JsonValueKind.Array)
            return v.EnumerateArray().Select(x => x.ToString().Trim()).Where(x => x.Length > 0).Distinct().ToList();
        return (Raw(key) ?? "").Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries)
            .Select(x => x.Trim()).Where(x => x.Length > 0).Distinct().ToList();
    }
}
