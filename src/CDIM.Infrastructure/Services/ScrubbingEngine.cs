using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace CDIM.Infrastructure.Services;

/// <summary>
/// Evaluates the configuration saved from Package Configuration:
///   * Validation-rule conditions   ({"conditions":[{column,operator,valueType,value}]})
///   * Output &amp; Mapping config  ({"branches":[...],"else":{...}}) incl. conversion steps and lookup tables.
/// The behaviour mirrors the live preview in wwwroot/js/output-mapping.js.
/// </summary>
internal static class ScrubbingEngine
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // ───────────────────────── value helpers ─────────────────────────
    public static string Norm(string? s) => (s ?? string.Empty).Trim().ToLowerInvariant();

    public static bool TryNum(string? s, out double n)
    {
        n = 0;
        var t = Regex.Replace(s ?? string.Empty, @"[$,\s]", "");
        return Regex.IsMatch(t, @"^-?\d*\.?\d+$") && double.TryParse(t, NumberStyles.Float, Inv, out n);
    }

    public static bool TryDate(string? s, out DateTime d)
    {
        d = default;
        s = (s ?? string.Empty).Trim();
        if (s.Length == 0) return false;
        try
        {
            Match m;
            if ((m = Regex.Match(s, @"^(\d{1,2})/(\d{1,2})/(\d{4})$")).Success)
            { d = new DateTime(int.Parse(m.Groups[3].Value), int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value)); return true; }
            if ((m = Regex.Match(s, @"^(\d{4})-(\d{2})-(\d{2})")).Success)
            { d = new DateTime(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)); return true; }
            if ((m = Regex.Match(s, @"^(\d{4})(\d{2})(\d{2})$")).Success)
            { d = new DateTime(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), int.Parse(m.Groups[3].Value)); return true; }
            if (Regex.IsMatch(s, @"^\d{5}(\.\d+)?$"))
            { d = DateTime.FromOADate(double.Parse(s, Inv)).Date; return true; }
            if (DateTime.TryParse(s, Inv, DateTimeStyles.None, out var any)) { d = any.Date; return true; }
        }
        catch (ArgumentException) { }
        return false;
    }

    public static string FmtDate(DateTime d, string f) => f switch
    {
        "YYYY-MM-DD" => d.ToString("yyyy-MM-dd", Inv),
        "YYYYMMDD"   => d.ToString("yyyyMMdd", Inv),
        _            => d.ToString("MM/dd/yyyy", Inv)
    };

    private static string Tidy(double n) =>
        double.Parse(n.ToString("G12", Inv), Inv).ToString("0.###############", Inv);

    private static bool MatchPattern(string v, string pat)
    {
        try
        {
            if (pat.StartsWith('^')) return Regex.IsMatch(v, pat);
            var sb = new StringBuilder("^");
            foreach (var ch in pat)
                sb.Append(ch == '9' ? @"\d" : ch == 'A' ? "[A-Za-z]" : Regex.Escape(ch.ToString()));
            sb.Append('$');
            return Regex.IsMatch(v, sb.ToString());
        }
        catch (ArgumentException) { return false; }
    }

    // ───────────────────────── conditions ─────────────────────────
    private static string NormOp(string op)
    {
        op = (op ?? string.Empty).Trim().ToLowerInvariant();
        return op switch
        {
            "does not equal"                          => "not_equals",
            "does not match pattern"                  => "not_matches_pattern",
            "is not a valid date"                     => "is_not_valid_date",
            "is not n digits (dashes ignored)"        => "is_not_n_digits",
            "is not a number ($ and , ignored)"       => "is_not_number",
            "is in lookup table"                      => "is_in_lookup_table",
            "is not in lookup table"                  => "is_not_in_lookup_table",
            _                                         => op.Replace(' ', '_')
        };
    }

    /// <summary>True when the condition holds (for a validation rule: the row FAILS).</summary>
    public static bool EvalCondition(string op, string lhs, string rhs, Func<string, string, bool> inLookup)
    {
        switch (NormOp(op))
        {
            case "equals":               return Norm(lhs) == Norm(rhs);
            case "not_equals":           return Norm(lhs) != Norm(rhs);
            case "is_empty":             return lhs.Trim() == "";
            case "is_not_empty":         return lhs.Trim() != "";
            case "is_one_of":            return rhs.Split(',').Select(Norm).Contains(Norm(lhs));
            case "is_not_one_of":        return !rhs.Split(',').Select(Norm).Contains(Norm(lhs));
            case "is_in_lookup_table":   return inLookup(rhs, lhs);
            case "is_not_in_lookup_table": return !inLookup(rhs, lhs);
            case "not_matches_pattern":  return !MatchPattern(lhs, rhs);
            case "is_before":            return TryDate(lhs, out var a1) && TryDate(rhs, out var b1) && a1 < b1;
            case "is_after":             return TryDate(lhs, out var a2) && TryDate(rhs, out var b2) && a2 > b2;
            case "is_after_today":       return TryDate(lhs, out var a3) && a3.Date > DateTime.Today;
            case "is_greater_than":      return TryNum(lhs, out var n1) && TryNum(rhs, out var m1) && n1 > m1;
            case "is_less_than":         return TryNum(lhs, out var n2) && TryNum(rhs, out var m2) && n2 < m2;
            case "is_not_valid_date":    return !TryDate(lhs, out _);
            case "is_longer_than":       return lhs.Length > (int.TryParse(rhs, out var len) ? len : 0);
            case "is_not_n_digits":
            {
                var d = lhs.Replace("-", "");
                return !(Regex.IsMatch(d, @"^\d+$") && d.Length == (int.TryParse(rhs, out var nd) ? nd : 0));
            }
            case "is_not_number":        return !TryNum(lhs, out _);
        }
        return false;
    }

    /// <summary>Validation rule saved as {"conditions":[...]}. Returns true when the row fails the rule.</summary>
    public static bool RuleFails(JsonArray conditions, string mode, Func<string, string> get,
                                 Func<string, string, bool> inLookup, out string firstField)
    {
        firstField = string.Empty;
        var results = new List<bool>();
        foreach (var c in conditions)
        {
            var col = (string?)c?["column"] ?? string.Empty;
            if (firstField.Length == 0) firstField = col;
            var op  = (string?)c?["operator"] ?? "equals";
            var vt  = (string?)c?["valueType"] ?? "Value";
            var val = (string?)c?["value"] ?? string.Empty;
            var rhs = string.Equals(vt, "Column", StringComparison.OrdinalIgnoreCase) ? get(val) : val;
            results.Add(EvalCondition(op, get(col), rhs, inLookup));
        }
        if (results.Count == 0) return false;
        return string.Equals(mode, "ANY", StringComparison.OrdinalIgnoreCase)
            ? results.Any(r => r) : results.All(r => r);
    }

    // ───────────────────────── conversion steps ─────────────────────────
    private readonly record struct Step(string? Value, string? Fail, string Sev);
    private static Step Ok(string v) => new(v, null, "Error");
    private static Step Bad(string why, string sev = "Error") => new(null, why, sev);

    public static bool IsFormatStep(string label) =>
        Regex.IsMatch(label, @"^(Date to|Format as|Add (prefix|suffix)|Pad |Number format|To decimal|Round to)");

    private static Step ApplyStep(string label, string s, Func<string, string> get)
    {
        Match m;
        double n; DateTime d;

        if (label == "Trim") return Ok(s.Trim());
        if (label == "Trim + collapse inner spaces") return Ok(Regex.Replace(s.Trim(), @"\s+", " "));
        if ((m = Regex.Match(label, @"^Trim (leading|trailing) spaces( \+ collapse inner)?$")).Success)
        {
            s = m.Groups[1].Value == "leading" ? s.TrimStart() : s.TrimEnd();
            return Ok(m.Groups[2].Success ? Regex.Replace(s, @"\s+", " ") : s);
        }
        if (label == "Collapse spaces") return Ok(Regex.Replace(s, @"\s+", " "));
        if (label == "Remove accents")
        {
            var sb = new StringBuilder();
            foreach (var ch in s.Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(ch) != UnicodeCategory.NonSpacingMark) sb.Append(ch);
            return Ok(sb.ToString().Normalize(NormalizationForm.FormC));
        }
        if (label == "Remove non-printing characters")
            return Ok(Regex.Replace(s, "[\u0000-\u001f\u007f-\u009f​-‍﻿]", ""));
        if ((m = Regex.Match(label, "^Remove \"(.*)\"$")).Success)
        { var chars = m.Groups[1].Value; return Ok(new string(s.Where(c => !chars.Contains(c)).ToArray())); }
        if ((m = Regex.Match(label, @"^Keep only (digits|letters|letters and digits)$")).Success)
            return Ok(Regex.Replace(s, m.Groups[1].Value == "digits" ? @"\D" : m.Groups[1].Value == "letters" ? "[^A-Za-z]" : "[^A-Za-z0-9]", ""));
        if (label == "Uppercase") return Ok(s.ToUpperInvariant());
        if (label == "Lowercase") return Ok(s.ToLowerInvariant());
        if (label == "Proper case")
        {
            var t = Regex.Replace(s.ToLowerInvariant(), @"(^|[\s\-'])([a-z])", x => x.Groups[1].Value + x.Groups[2].Value.ToUpperInvariant());
            return Ok(Regex.Replace(t, @"\bMc([a-z])", x => "Mc" + x.Groups[1].Value.ToUpperInvariant()));
        }
        if ((m = Regex.Match(label, "^Replace \"(.*)\" with \"(.*)\"$")).Success)
            return Ok(s == m.Groups[1].Value ? m.Groups[2].Value : s);
        if ((m = Regex.Match(label, @"^Replace list: (.*)$")).Success)
        {
            foreach (var p in m.Groups[1].Value.Split(';'))
            {
                var k = p.IndexOf('=');
                if (k > 0 && s == p[..k].Trim()) { s = p[(k + 1)..].Trim(); break; }
            }
            return Ok(s);
        }
        if ((m = Regex.Match(label, @"^Format as (.+)$")).Success)
        {
            var pat = m.Groups[1].Value;
            var digits = Regex.Replace(s, @"\D", "");
            if (digits.Length != pat.Count(c => c == '9')) return Bad("digit count does not fit pattern");
            int i = 0;
            return Ok(new string(pat.Select(c => c == '9' ? digits[i++] : c).ToArray()));
        }
        if ((m = Regex.Match(label, "^Add (prefix|suffix) \"(.*)\"$")).Success)
            return Ok(m.Groups[1].Value == "prefix" ? m.Groups[2].Value + s : s + m.Groups[2].Value);
        if ((m = Regex.Match(label, "^Pad left with \"(.)\" to (\\d+)$")).Success)
            return Ok(s.PadLeft(int.Parse(m.Groups[2].Value), m.Groups[1].Value[0]));
        if ((m = Regex.Match(label, "^Pad right with \"(.)\" to (\\d+)$")).Success)
            return Ok(s.PadRight(int.Parse(m.Groups[2].Value), m.Groups[1].Value[0]));

        bool isNum = TryNum(s, out n);
        const string NotNum = "not a number";

        if ((m = Regex.Match(label, @"^Number format \((\d+) dp, (commas|no commas)\)$")).Success)
            return !isNum ? Bad(NotNum) : Ok(n.ToString((m.Groups[2].Value == "commas" ? "N" : "F") + m.Groups[1].Value, Inv));
        if ((m = Regex.Match(label, @"^To decimal \((\d+)\)$")).Success)
            return !isNum ? Bad(NotNum) : Ok(n.ToString("F" + m.Groups[1].Value, Inv));
        if ((m = Regex.Match(label, @"^Round to (\d+) dp \((nearest|up|down)\)$")).Success)
        {
            if (!isNum) return Bad(NotNum);
            int dp = int.Parse(m.Groups[1].Value); double f = Math.Pow(10, dp);
            double r = m.Groups[2].Value == "up" ? Math.Ceiling(n * f) / f
                     : m.Groups[2].Value == "down" ? Math.Floor(n * f) / f
                     : Math.Round(n * f, MidpointRounding.AwayFromZero) / f;
            return Ok(r.ToString("F" + dp, Inv));
        }
        if ((m = Regex.Match(label, @"^Multiply by \{src\.([^}]+)\}$")).Success)
        {
            if (!isNum) return Bad(NotNum);
            return TryNum(get(m.Groups[1].Value), out var o) ? Ok(Tidy(n * o)) : Bad(NotNum);
        }
        if ((m = Regex.Match(label, @"^Multiply by ([\d.]+)$")).Success)
            return !isNum ? Bad(NotNum) : Ok(Tidy(n * double.Parse(m.Groups[1].Value, Inv)));
        if ((m = Regex.Match(label, @"^Divide by ([\d.]+)$")).Success)
        {
            if (!isNum) return Bad(NotNum);
            var dv = double.Parse(m.Groups[1].Value, Inv);
            return dv == 0 ? Bad("divide by zero") : Ok(Tidy(n / dv));
        }
        if ((m = Regex.Match(label, @"^Add (-?[\d.]+)$")).Success)
            return !isNum ? Bad(NotNum) : Ok(Tidy(n + double.Parse(m.Groups[1].Value, Inv)));
        if (label == "Absolute value") return !isNum ? Bad(NotNum) : Ok(Tidy(Math.Abs(n)));
        if (label == "Flip sign")      return !isNum ? Bad(NotNum) : Ok(Tidy(-n));

        const string NotDate = "not a valid date";
        if ((m = Regex.Match(label, @"^Date to (.+?)( from (.+))?$")).Success)
            return TryDate(s, out d) ? Ok(FmtDate(d, m.Groups[1].Value)) : Bad(NotDate);
        if ((m = Regex.Match(label, @"^Add (-?\d+) (days|months|years)$")).Success)
        {
            if (!TryDate(s, out d)) return Bad(NotDate);
            int k = int.Parse(m.Groups[1].Value);
            d = m.Groups[2].Value == "days" ? d.AddDays(k) : m.Groups[2].Value == "months" ? d.AddMonths(k) : d.AddYears(k);
            return Ok(FmtDate(d, "MM/DD/YYYY"));
        }
        if (label is "First day of the month" or "Last day of the month" or "First day of the next month")
        {
            if (!TryDate(s, out d)) return Bad(NotDate);
            d = label == "Last day of the month" ? new DateTime(d.Year, d.Month, 1).AddMonths(1).AddDays(-1)
              : label == "First day of the next month" ? new DateTime(d.Year, d.Month, 1).AddMonths(1)
              : new DateTime(d.Year, d.Month, 1);
            return Ok(FmtDate(d, "MM/DD/YYYY"));
        }
        if ((m = Regex.Match(label, @"^(Age on|Years of service on) (.+)$")).Success)
        {
            if (!TryDate(s, out d) || !TryDate(m.Groups[2].Value, out var asof)) return Bad(NotDate);
            int yrs = asof.Year - d.Year;
            if (asof.Month < d.Month || (asof.Month == d.Month && asof.Day < d.Day)) yrs--;
            return Ok(Math.Max(yrs, 0).ToString(Inv));
        }
        if ((m = Regex.Match(label, "^Combine with \\{src\\.([^}]+)\\} using \"(.*)\"$")).Success)
            return Ok(string.Join(m.Groups[2].Value, new[] { s, get(m.Groups[1].Value) }.Where(x => x != "")));
        if ((m = Regex.Match(label, "^Split on \"(.*)\", keep part (\\d+)$")).Success)
        {
            var parts = m.Groups[1].Value.Length == 0 ? new[] { s } : s.Split(m.Groups[1].Value);
            int part = Math.Max(int.Parse(m.Groups[2].Value), 1);
            return part > parts.Length ? Bad("part does not exist") : Ok(parts[part - 1].Trim());
        }
        if ((m = Regex.Match(label, @"^Take (\d+) characters from position (\d+)$")).Success)
        {
            int len = int.Parse(m.Groups[1].Value), start = Math.Max(int.Parse(m.Groups[2].Value), 1);
            return s.Length < start - 1 + len ? Bad("value too short") : Ok(s.Substring(start - 1, len));
        }
        if ((m = Regex.Match(label, "^Default \"(.*)\" if empty$")).Success)
            return Ok(s.Trim() == "" ? m.Groups[1].Value : s);
        if ((m = Regex.Match(label, @"^If empty use \{src\.([^}]+)\}$")).Success)
            return Ok(s.Trim() == "" ? get(m.Groups[1].Value) : s);
        if ((m = Regex.Match(label, @"^Fail row \((Critical|Warning)\) if (.+)$")).Success)
        {
            var sev = m.Groups[1].Value == "Warning" ? "Warning" : "Error";
            var when = m.Groups[2].Value;
            if (when == "empty" && s.Trim() == "") return Bad("empty", sev);
            if (when == "not a number" && !TryNum(s, out _)) return Bad("not a number", sev);
            if (when == "not a valid date" && !TryDate(s, out _)) return Bad("not a valid date", sev);
            return Ok(s);
        }
        return Ok(s);   // unknown / legacy label: pass the value through unchanged
    }

    // ───────────────────────── output mapping ─────────────────────────
    public sealed class MapResult
    {
        public bool    Written;
        public string  Value = string.Empty;
        public string? Fail;
        public string  FailCode = "MAP-ROW";
        public string  FailSeverity = "Error";
        public bool    FormatLocked;
    }

    private static string StripSrc(string? v)
    {
        v = (v ?? string.Empty).Trim();
        return v.StartsWith("{src.") && v.EndsWith('}') ? v[5..^1] : v;
    }

    private static (MapResult res, bool miss) Produce(JsonNode? outNode, JsonArray? steps, Func<string, string> get,
                                                       Func<int, string, string?> lookupFind)
    {
        var r = new MapResult();
        var kind = (string?)outNode?["kind"] ?? "blank";
        var value = (string?)outNode?["value"] ?? string.Empty;
        string v;
        switch (kind)
        {
            case "blank": return (r, false);
            case "lookup":
            {
                if (!int.TryParse(value, out var tid)) { r.Fail = "lookup table is not set"; return (r, false); }
                var hit = lookupFind(tid, get(StripSrc((string?)outNode?["on"])));
                if (hit is null) { r.Fail = "value not found in lookup table"; r.FailCode = "LKP-008"; return (r, true); }
                v = hit; break;
            }
            case "column": v = get(StripSrc(value)); break;
            default:       v = value; break;
        }
        if (steps != null)
            foreach (var st in steps)
            {
                var label = (string?)st ?? string.Empty;
                if (IsFormatStep(label)) r.FormatLocked = true;
                var sr = ApplyStep(label, v, get);
                if (sr.Fail != null)
                {
                    r.Fail = sr.Fail; r.FailSeverity = sr.Sev;
                    r.Written = false; r.Value = string.Empty;
                    return (r, false);
                }
                v = sr.Value ?? string.Empty;
            }
        r.Written = true; r.Value = v;
        return (r, false);
    }

    /// <summary>Runs a column's saved mapping for one row. defaultColumn = the column's Source Field.</summary>
    public static MapResult RunMapping(string? config, string defaultColumn, Func<string, string> get,
                                       Func<int, string, string?> lookupFind, Func<string, string, bool> inLookup)
    {
        JsonNode? root = null;
        try { root = JsonNode.Parse(string.IsNullOrWhiteSpace(config) ? "{}" : config); } catch { }

        var defOut = new JsonObject { ["kind"] = string.IsNullOrEmpty(defaultColumn) ? "blank" : "column", ["value"] = defaultColumn };

        if (root?["branches"] is JsonArray branches)
        {
            foreach (var b in branches)
            {
                var when = b?["when"] as JsonArray ?? new JsonArray();
                bool matches = true;
                if (when.Count > 0)
                {
                    var any = string.Equals((string?)b?["match"], "ANY", StringComparison.OrdinalIgnoreCase);
                    var res = when.Select(w =>
                    {
                        var rhs = (string?)w?["kind"] == "column" ? get((string?)w?["value"] ?? "") : (string?)w?["value"] ?? "";
                        return EvalCondition((string?)w?["op"] ?? "equals", get((string?)w?["field"] ?? ""), rhs, inLookup);
                    }).ToList();
                    matches = any ? res.Any(x => x) : res.All(x => x);
                }
                if (!matches) continue;
                var (pr, miss) = Produce(b?["out"], b?["steps"] as JsonArray, get, lookupFind);
                if (miss) continue;           // lookup miss: next branch, or Else
                return pr;
            }
        }
        var elseNode = root?["else"];
        var (er, _) = Produce(elseNode?["out"] ?? defOut, elseNode?["steps"] as JsonArray, get, lookupFind);
        return er;
    }
}
