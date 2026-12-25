using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using CDIM.Core.Interfaces.Services;
using CDIM.Core.Models;
using ClosedXML.Excel;
using Microsoft.Extensions.Logging;

namespace CDIM.Infrastructure.Services;

/// <summary>
/// Census file scrubbing engine.
///
/// Config key convention (matches ClientsController.SerializeRuleConfig):
///   required     → { "field": "SSN" }
///   no_duplicate → { "field": "SSN" }
///   regex        → { "field": "SSN", "pattern": "^\\d{9}$" }
///   date_format  → { "field": "DateOfBirth", "format": "MM/dd/yyyy" }
///   range        → { "field": "Salary", "min": "0", "max": "999999" }
///   formula      → { "fields": "...", "expression": "..." }
///
/// Severity convention:
///   RuleKey starts with "W" (case-insensitive) → Warning  (row kept in Scrubbed, also in Error Report)
///   Everything else                             → Error    (row excluded from Scrubbed, goes to Error Report only)
/// </summary>
public class CensusProcessingService : ICensusProcessingService
{
    private readonly IValidationRuleService          _ruleService;
    private readonly ILogger<CensusProcessingService> _logger;
    private readonly IOutputColumnService             _ocSvc;
    private readonly ISourceFieldService              _sfSvc;
    private readonly IClientPackageService            _pkgSvc;

    // ── State name → 2-letter code ──────────────────────────────────────────
    private static readonly Dictionary<string, string> StateCodes =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["Alabama"]="AL",["Alaska"]="AK",["Arizona"]="AZ",["Arkansas"]="AR",
            ["California"]="CA",["Colorado"]="CO",["Connecticut"]="CT",["Delaware"]="DE",
            ["Florida"]="FL",["Georgia"]="GA",["Hawaii"]="HI",["Idaho"]="ID",
            ["Illinois"]="IL",["Indiana"]="IN",["Iowa"]="IA",["Kansas"]="KS",
            ["Kentucky"]="KY",["Louisiana"]="LA",["Maine"]="ME",["Maryland"]="MD",
            ["Massachusetts"]="MA",["Michigan"]="MI",["Minnesota"]="MN",["Mississippi"]="MS",
            ["Missouri"]="MO",["Montana"]="MT",["Nebraska"]="NE",["Nevada"]="NV",
            ["New Hampshire"]="NH",["New Jersey"]="NJ",["New Mexico"]="NM",["New York"]="NY",
            ["North Carolina"]="NC",["North Dakota"]="ND",["Ohio"]="OH",["Oklahoma"]="OK",
            ["Oregon"]="OR",["Pennsylvania"]="PA",["Rhode Island"]="RI",["South Carolina"]="SC",
            ["South Dakota"]="SD",["Tennessee"]="TN",["Texas"]="TX",["Utah"]="UT",
            ["Vermont"]="VT",["Virginia"]="VA",["Washington"]="WA",["West Virginia"]="WV",
            ["Wisconsin"]="WI",["Wyoming"]="WY",["District of Columbia"]="DC",
            ["AL"]="AL",["AK"]="AK",["AZ"]="AZ",["AR"]="AR",["CA"]="CA",["CO"]="CO",
            ["CT"]="CT",["DE"]="DE",["FL"]="FL",["GA"]="GA",["HI"]="HI",["ID"]="ID",
            ["IL"]="IL",["IN"]="IN",["IA"]="IA",["KS"]="KS",["KY"]="KY",["LA"]="LA",
            ["ME"]="ME",["MD"]="MD",["MA"]="MA",["MI"]="MI",["MN"]="MN",["MS"]="MS",
            ["MO"]="MO",["MT"]="MT",["NE"]="NE",["NV"]="NV",["NH"]="NH",["NJ"]="NJ",
            ["NM"]="NM",["NY"]="NY",["NC"]="NC",["ND"]="ND",["OH"]="OH",["OK"]="OK",
            ["OR"]="OR",["PA"]="PA",["RI"]="RI",["SC"]="SC",["SD"]="SD",["TN"]="TN",
            ["TX"]="TX",["UT"]="UT",["VT"]="VT",["VA"]="VA",["WA"]="WA",["WV"]="WV",
            ["WI"]="WI",["WY"]="WY",["DC"]="DC"
        };

    private static readonly string[] OutputHeaders =
    {
        "EmployeeSSN","LastName","FirstName","BirthDate",
        "EmploymentStatus","EmploymentType","TerminationDate",
        "StateCode","ZipCode","AnnualSalary","PayPeriodsPerYear"
    };

    // Common aliases for column names that may differ between Excel files and rule configs
    private static readonly Dictionary<string, string[]> ColumnAliases =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["SSN"]             = ["SSN","EmployeeSSN","Employee SSN","Social Security Number","SocialSecurityNumber"],
            ["Last Name"]       = ["Last Name","LastName","Surname","FamilyName","Last_Name"],
            ["First Name"]      = ["First Name","FirstName","GivenName","Given Name","First_Name"],
            ["Date of Birth"]   = ["Date of Birth","DateOfBirth","DOB","BirthDate","Birth Date","Date_of_Birth"],
            ["Status"]          = ["Status","EmploymentStatus","Employment Status","Emp Status"],
            ["Employment Type"] = ["Employment Type","EmploymentType","EmpType","Emp Type","Employment_Type"],
            ["Termination Date"]= ["Termination Date","TerminationDate","TermDate","Term Date"],
            ["State"]           = ["State","StateCode","State Code"],
            ["Zip Code"]        = ["Zip Code","ZipCode","Zip","PostalCode","Postal Code","Zip_Code"],
            ["Salary"]          = ["Salary","AnnualSalary","Annual Salary","Pay","Compensation","Wages"],
            ["Salary Type"]     = ["Salary Type","SalaryType","PayType","Pay Type","PayFrequency","Salary_Type"],
        };

    public CensusProcessingService(
        IValidationRuleService             ruleService,
        ILogger<CensusProcessingService>   logger,
        IOutputColumnService               ocSvc,
        ISourceFieldService                sfSvc,
        IClientPackageService              pkgSvc)
    {
        _ruleService = ruleService;
        _logger      = logger;
        _ocSvc       = ocSvc;
        _sfSvc       = sfSvc;
        _pkgSvc      = pkgSvc;
    }

    // ── Public entry point ──────────────────────────────────────────────────
    public async Task<ProcessingResult> ProcessAsync(
        Stream    fileStream,
        string    originalFileName,
        int       clientPackageId,
        CancellationToken ct = default,
        IProgress<int>? progress = null)
    {
        progress?.Report(1);
        var allRules = (await _ruleService.GetRulesAsync(clientPackageId))
                       .Where(r => r.IsActive)
                       .OrderBy(r => r.SortOrder)
                       .ToList();

        _logger.LogInformation(
            "Processing '{File}' | PackageId={Pkg} | Rules loaded={Count}",
            originalFileName, clientPackageId, allRules.Count);

        if (allRules.Count == 0)
            _logger.LogWarning(
                "No active validation rules found for PackageId={Pkg}. All rows will pass to scrubbed output.",
                clientPackageId);

        // ── Package configuration: source columns, output & mapping, lookup tables ──
        var sourceFields = (await _sfSvc.GetFieldsAsync(clientPackageId)).OrderBy(f => f.SortOrder).ToList();
        var outCols      = (await _ocSvc.GetColumnsAsync(clientPackageId))
                           .Where(c => c.IsActive).OrderBy(c => c.SortOrder).ToList();

        var lookupById   = new Dictionary<int, Dictionary<string, string>>();
        var lookupByName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in await _ocSvc.GetLookupTablesAsync(clientPackageId))
        {
            var full = await _ocSvc.GetLookupTableAsync(clientPackageId, t.LookupTableId);
            if (full == null) continue;
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var v in full.Values)
                map.TryAdd((v.FileValue ?? string.Empty).Trim(), v.OutputValue ?? string.Empty);
            lookupById[full.LookupTableId] = map;
            lookupByName[full.TableName.Trim()] = full.LookupTableId;
        }
        string? LookupFind(int id, string value) =>
            lookupById.TryGetValue(id, out var m) && m.TryGetValue((value ?? string.Empty).Trim(), out var o) ? o : null;
        bool InLookup(string tableRef, string value)
        {
            tableRef = (tableRef ?? string.Empty).Trim();
            int id = lookupByName.TryGetValue(tableRef, out var byName) ? byName
                   : int.TryParse(tableRef, out var byId) ? byId : -1;
            return LookupFind(id, value) != null;
        }

        // Output column name -> its source field (rules may be attached to either name)
        var outToSrc = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var oc in outCols)
        {
            var src = (oc.SourceField ?? string.Empty).Trim();
            if (src.StartsWith("{src.") && src.EndsWith('}')) src = src[5..^1];
            if (src.Length > 0) outToSrc[oc.OutputColumnName.Trim()] = src;
        }

        // ── 1. Read source sheet ─────────────────────────────────────────────
        using var wb = new XLWorkbook(fileStream);
        var ws = wb.Worksheets.FirstOrDefault(s =>
                        string.Equals(s.Name, "Raw", StringComparison.OrdinalIgnoreCase))
                 ?? wb.Worksheets.First();

        var headerRow = ws.Row(1);
        int lastCol   = headerRow.LastCellUsed()?.Address.ColumnNumber ?? 0;

        // Build column-name → column-number map (case-insensitive)
        var colMap = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int c = 1; c <= lastCol; c++)
        {
            var h = SafeCellText(headerRow.Cell(c));
            if (!string.IsNullOrEmpty(h))
                colMap[h] = c;
        }

        _logger.LogInformation("Source columns: {Cols}", string.Join(", ", colMap.Keys));

        int lastDataRow = ws.LastRowUsed()?.RowNumber() ?? 1;
        int totalRows   = Math.Max(0, lastDataRow - 1);

        // ── Helpers ──────────────────────────────────────────────────────────
        // Resolve a logical field name to the actual value in the row.
        // Tries exact match, then aliases, then substring match.
        string GetCell(IXLRow row, string fieldName)
        {
            if (string.IsNullOrWhiteSpace(fieldName)) return string.Empty;

            if (!colMap.ContainsKey(fieldName) && outToSrc.TryGetValue(fieldName.Trim(), out var mappedSrc))
                fieldName = mappedSrc;

            if (colMap.TryGetValue(fieldName, out int col))
                return SafeCellText(row.Cell(col));

            if (ColumnAliases.TryGetValue(fieldName, out var aliases))
                foreach (var alias in aliases)
                    if (colMap.TryGetValue(alias, out col))
                        return SafeCellText(row.Cell(col));

            // Partial / substring match as last resort
            foreach (var key in colMap.Keys)
                if (key.Contains(fieldName, StringComparison.OrdinalIgnoreCase) ||
                    fieldName.Contains(key, StringComparison.OrdinalIgnoreCase))
                    return SafeCellText(row.Cell(colMap[key]));

            return string.Empty;
        }

        progress?.Report(5);

        // ── 2. Run validation row by row ─────────────────────────────────────
        var errors         = new List<ProcessingError>();
        var errorRowSet    = new HashSet<int>();         // rows failing ≥1 error rule
        var seenValues     = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        var ruleFailCounts = new Dictionary<string, int>();
        var mappedRows     = new Dictionary<int, object?[]>();   // sheet row -> mapped output cells

        for (int rowIdx = 2; rowIdx <= lastDataRow; rowIdx++)
        {
            var row     = ws.Row(rowIdx);
            int dataRow = rowIdx - 1;
            if (progress != null && (rowIdx & 255) == 0) progress.Report(5 + (int)(80L * rowIdx / Math.Max(1, lastDataRow)));

            var firstName = GetCell(row, "First Name");
            var lastName  = GetCell(row, "Last Name");
            var employee  = BuildEmployeeName(firstName, lastName);

            foreach (var rule in allRules)
            {
                string  fieldName;
                string? violation;

                // Rules built in Package Configuration > Validation Rules: {"conditions":[...]}
                if (TryGetConditions(rule.RuleConfig, out var conds))
                {
                    bool fails = ScrubbingEngine.RuleFails(conds!, rule.ConditionMode,
                                    f => GetCell(row, f), InLookup, out fieldName);
                    violation = !fails ? null
                        : !string.IsNullOrWhiteSpace(rule.ReportMessage) ? rule.ReportMessage
                        : $"Rule '{rule.RuleName}' failed" + (fieldName.Length > 0 ? $" on '{fieldName}'" : "");
                }
                else
                {
                    var cfg   = ParseConfig(rule.RuleConfig);
                    // "field" is the key the controller saves (SerializeRuleConfig uses "field" not "TargetField")
                    fieldName = cfg.GetValueOrDefault("field",
                                cfg.GetValueOrDefault("TargetField", "")).Trim();
                    violation = EvaluateRule(rule, cfg, fieldName, row, GetCell, dataRow, seenValues);
                }

                if (violation == null) continue;

                // Severity: rule Severity = Warning, or "W" key prefix → Warning (row stays in scrubbed)
                bool isWarning = IsWarning(rule);
                if (!isWarning)
                    errorRowSet.Add(rowIdx);

                ruleFailCounts[rule.RuleKey] = ruleFailCounts.GetValueOrDefault(rule.RuleKey, 0) + 1;

                errors.Add(new ProcessingError
                {
                    Row      = dataRow,
                    Employee = employee,
                    RuleCode = rule.RuleKey,
                    Severity = isWarning ? "Warning" : "Error",
                    Field    = fieldName,
                    Message  = violation
                });
            }

            // ── Source column checks (Package Configuration > Source Columns) ────────
            void AddErr(string code, string field, string msg, string sev = "Error")
            {
                if (sev == "Error") errorRowSet.Add(rowIdx);
                ruleFailCounts[code] = ruleFailCounts.GetValueOrDefault(code, 0) + 1;
                errors.Add(new ProcessingError { Row = dataRow, Employee = employee, RuleCode = code,
                                                 Severity = sev, Field = field, Message = msg });
            }
            foreach (var sf in sourceFields)
            {
                var val = GetCell(row, sf.FieldName);
                if (val.Length == 0)
                {
                    if (sf.IsRequired) AddErr("SRC-REQ", sf.FieldName, $"'{sf.FieldName}' is required but missing or empty");
                    continue;
                }
                if (sf.MaxLength.HasValue && sf.MaxLength.Value > 0 && val.Length > sf.MaxLength.Value)
                    AddErr("SRC-LEN", sf.FieldName, $"'{sf.FieldName}' is {val.Length} characters; maximum is {sf.MaxLength.Value}");

                switch ((sf.DataType ?? "String").Trim().ToLowerInvariant())
                {
                    case "date":
                        if (!TryParseDate(val, out _) && !ScrubbingEngine.TryDate(val, out _))
                            AddErr("SRC-TYPE", sf.FieldName, $"'{sf.FieldName}' value '{val}' is not a valid date");
                        break;
                    case "number":
                        if (!ScrubbingEngine.TryNum(val, out _))
                            AddErr("SRC-TYPE", sf.FieldName, $"'{sf.FieldName}' value '{val}' is not a number");
                        break;
                    case "boolean":
                        if (!new[] { "y", "n", "yes", "no", "true", "false", "t", "f", "1", "0" }.Contains(val.ToLowerInvariant()))
                            AddErr("SRC-TYPE", sf.FieldName, $"'{sf.FieldName}' value '{val}' is not a Yes/No value");
                        break;
                    default:
                        var pat = sf.FormatPattern?.Trim() ?? string.Empty;
                        if (pat.Length > 0 && (pat.StartsWith('^') || pat.Contains('\\') || pat.Contains('[')))
                        {
                            try
                            {
                                if (!Regex.IsMatch(val, pat))
                                    AddErr("SRC-FMT", sf.FieldName, $"'{sf.FieldName}' value '{val}' does not match the required format");
                            }
                            catch (ArgumentException) { /* a display hint, not a regex */ }
                        }
                        break;
                }
            }

            // ── Output & Mapping (Package Configuration > Output & Mapping) ──────────
            if (outCols.Count > 0)
            {
                var cells = new object?[outCols.Count];
                for (int ci = 0; ci < outCols.Count; ci++)
                {
                    var oc  = outCols[ci];
                    var src = oc.SourceField ?? string.Empty;
                    if (src.StartsWith("{src.") && src.EndsWith('}')) src = src[5..^1];

                    var res = ScrubbingEngine.RunMapping(oc.ConversionConfig, src.Trim(),
                                  f => GetCell(row, f), LookupFind, InLookup);
                    if (res.Fail != null)
                    {
                        AddErr(res.FailCode, oc.OutputColumnName,
                               $"Output column '{oc.OutputColumnName}': {res.Fail}", res.FailSeverity);
                        continue;
                    }
                    cells[ci] = ToCell(oc, res);
                }
                mappedRows[rowIdx] = cells;
            }
        }

        progress?.Report(85);

        // ── 3. Build rule-result summary ─────────────────────────────────────
        var ruleResults = allRules.Select(r => new RuleCheckResult
        {
            RuleCode    = r.RuleKey,
            RuleName    = r.RuleName,
            Description = r.Description ?? string.Empty,
            FailCount   = ruleFailCounts.GetValueOrDefault(r.RuleKey, 0),
            Status      = ruleFailCounts.GetValueOrDefault(r.RuleKey, 0) == 0
                            ? "Pass"
                            : IsWarning(r)
                                ? "Warning"
                                : "Fail"
        }).ToList();

        // Source-column and mapping checks appear in the checklist too
        void AddCheck(string code, string name, string desc)
        {
            int fc = errors.Count(e => e.RuleCode == code);
            ruleResults.Add(new RuleCheckResult { RuleCode = code, RuleName = name, Description = desc,
                                                  FailCount = fc, Status = fc == 0 ? "Pass" : "Fail" });
        }
        if (sourceFields.Count > 0)
        {
            AddCheck("SRC-REQ",  "Source: required columns",  "Required source columns are not empty");
            AddCheck("SRC-LEN",  "Source: maximum length",    "Values fit the configured maximum length");
            AddCheck("SRC-TYPE", "Source: data type",         "Values match the column data type");
            AddCheck("SRC-FMT",  "Source: format",            "Values match the configured format");
        }
        if (outCols.Count > 0)
        {
            AddCheck("MAP-ROW", "Output mapping",   "Every output column could be produced");
            AddCheck("LKP-008", "Lookup tables",    "Values were found in their lookup table");
        }

        int validRecords = totalRows - errorRowSet.Count;

        _logger.LogInformation(
            "Result: Total={T} Scrubbed={V} ErrorRows={E} ErrorEvents={EE} Warnings={W}",
            totalRows, validRecords, errorRowSet.Count,
            errors.Count(e => e.Severity == "Error"),
            errors.Count(e => e.Severity == "Warning"));

        progress?.Report(88);

        // ── 4. Generate output files ─────────────────────────────────────────
        // Package Settings > Output File: file name pattern, format (Excel / CSV) and sheet name
        ClientPackage? outPkg = null;
        try { outPkg = await _pkgSvc.GetPackageAsync(clientPackageId); }
        catch (Exception ex) { _logger.LogWarning(ex, "Output File settings could not be loaded for package {Pkg}", clientPackageId); }
        // The output type follows the Format dropdown only: CSV writes a .csv file, Excel writes .xlsx
        var fmtText = (outPkg?.OutputFormat ?? string.Empty).Trim();
        bool   outCsv    = fmtText.StartsWith("CSV", StringComparison.OrdinalIgnoreCase);
        _logger.LogInformation("Output format for package {Pkg}: setting '{Fmt}', file name '{Name}', writing {Kind}",
            clientPackageId, fmtText, outPkg?.OutputFileName, outCsv ? "CSV" : "Excel");
        string sheetName = CleanSheetName(outPkg?.OutputSheetName);

        byte[] scrubbedBytes = outCols.Count > 0
            ? GenerateMappedScrubbed(outCols, mappedRows, errorRowSet, lastDataRow, sheetName)
            : GenerateScrubbed(ws, GetCell, errorRowSet, lastDataRow, sheetName);
        if (outCsv) scrubbedBytes = XlsxToCsv(scrubbedBytes);
        byte[] errorBytes    = GenerateErrorReport(ws, GetCell, errors, lastDataRow);

        var baseName   = Path.GetFileNameWithoutExtension(originalFileName);
        var dateSuffix = DateTime.Today.ToString("yyyyMMdd");

        progress?.Report(96);
        return new ProcessingResult
        {
            TotalRecords      = totalRows,
            ValidRecords      = validRecords,
            ErrorCount        = errors.Count(e => e.Severity == "Error"),
            WarningCount      = errors.Count(e => e.Severity == "Warning"),
            Errors            = errors,
            RuleResults       = ruleResults,
            ScrubbedFileBytes = scrubbedBytes,
            ErrorReportBytes  = errorBytes,
            ScrubbedFileName  = ResolveOutputName(outPkg, originalFileName, outCsv),
            ScrubbedContentType = outCsv ? "text/csv" : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            ErrorFileName     = $"{baseName}_ErrorReport_{dateSuffix}.xlsx"
        };
    }

    private static bool IsWarning(ValidationRule r) =>
        string.Equals(r.Severity, "Warning", StringComparison.OrdinalIgnoreCase) ||
        r.RuleKey.StartsWith("W", StringComparison.OrdinalIgnoreCase);

    private static bool TryGetConditions(string? json, out JsonArray? conds)
    {
        conds = null;
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            conds = JsonNode.Parse(json)?["conditions"] as JsonArray;
            return conds != null;
        }
        catch { return false; }
    }

    private static object? ToCell(OutputColumn col, ScrubbingEngine.MapResult r)
    {
        if (!r.Written || r.Value.Length == 0) return null;
        if (!r.FormatLocked)
        {
            if (string.Equals(col.ColumnType, "Date", StringComparison.OrdinalIgnoreCase) &&
                ScrubbingEngine.TryDate(r.Value, out var d)) return d;
            if (string.Equals(col.ColumnType, "Number", StringComparison.OrdinalIgnoreCase) &&
                ScrubbingEngine.TryNum(r.Value, out var n)) return n;
        }
        return r.Value;
    }

    // ── Package Settings > Output File helpers ───────────────────────────────
    private static string CleanSheetName(string? name)
    {
        var n = new string((name ?? string.Empty).Where(ch => "[]:*?/\\".IndexOf(ch) < 0).ToArray()).Trim();
        if (n.Length > 31) n = n[..31];
        return n.Length == 0 ? "Census" : n;
    }

    /// <summary>Census-{MMddyyyy}_ToBeLoaded.xlsx -> Census-12172026_ToBeLoaded.xlsx (extension follows the Format).</summary>
    private static string ResolveOutputName(ClientPackage? pkg, string originalFileName, bool csv)
    {
        var inv      = System.Globalization.CultureInfo.InvariantCulture;
        var baseName = Path.GetFileNameWithoutExtension(originalFileName);
        var pattern  = (pkg?.OutputFileName ?? string.Empty).Trim();
        string name;

        if (pattern.Length == 0)
            name = $"{baseName}_Scrubbed_{DateTime.Today.ToString("yyyyMMdd", inv)}";
        else
        {
            name = Regex.Replace(pattern, @"\{([^{}]+)\}", m =>
            {
                var t = m.Groups[1].Value.Trim();
                if (t.Equals("FileName", StringComparison.OrdinalIgnoreCase) || t.Equals("OriginalName", StringComparison.OrdinalIgnoreCase)) return baseName;
                if (t.Equals("Client", StringComparison.OrdinalIgnoreCase) || t.Equals("ClientName", StringComparison.OrdinalIgnoreCase))   return pkg?.ClientName ?? string.Empty;
                if (t.Equals("Package", StringComparison.OrdinalIgnoreCase) || t.Equals("PackageName", StringComparison.OrdinalIgnoreCase)) return pkg?.PackageName ?? string.Empty;
                try { return DateTime.Now.ToString(t, inv); }          // any date format: MMddyyyy, yyyyMMdd, yyyy-MM-dd_HHmm ...
                catch (FormatException) { return m.Value; }
            });

            var ext = Path.GetExtension(name);
            if (ext.Equals(".xlsx", StringComparison.OrdinalIgnoreCase) || ext.Equals(".xls", StringComparison.OrdinalIgnoreCase) ||
                ext.Equals(".csv",  StringComparison.OrdinalIgnoreCase) || ext.Equals(".txt", StringComparison.OrdinalIgnoreCase))
                name = name[..^ext.Length];
        }

        foreach (var bad in Path.GetInvalidFileNameChars()) name = name.Replace(bad, '_');
        name = name.Trim().TrimEnd('.');
        if (name.Length == 0) name = $"{baseName}_Scrubbed";
        return name + (csv ? ".csv" : ".xlsx");
    }

    private static byte[] XlsxToCsv(byte[] xlsx)
    {
        using var inMs = new MemoryStream(xlsx);
        using var wb   = new XLWorkbook(inMs);
        var ws  = wb.Worksheets.First();
        var sb  = new StringBuilder();
        var lastRow = ws.LastRowUsed()?.RowNumber()       ?? 0;
        var lastCol = ws.LastColumnUsed()?.ColumnNumber() ?? 0;

        static string Q(string v) =>
            v.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0 || v != v.Trim()
                ? "\"" + v.Replace("\"", "\"\"") + "\""
                : v;

        for (int r = 1; r <= lastRow; r++)
        {
            var parts = new string[lastCol];
            for (int c = 1; c <= lastCol; c++) parts[c - 1] = Q(SafeCellText(ws.Cell(r, c), false));
            sb.Append(string.Join(",", parts)).Append("\r\n");
        }
        return new UTF8Encoding(false).GetBytes(sb.ToString());
    }

    // ── Scrubbed output built from Output & Mapping columns ──────────────────
    private static byte[] GenerateMappedScrubbed(
        List<OutputColumn>          outCols,
        Dictionary<int, object?[]>  mappedRows,
        HashSet<int>                errorRowSet,
        int                         lastDataRow,
        string                      sheetName = "Census")
    {
        using var outWb = new XLWorkbook();
        var outWs = outWb.Worksheets.Add(sheetName);

        for (int c = 0; c < outCols.Count; c++)
            outWs.Cell(1, c + 1).Value = outCols[c].OutputColumnName;
        outWs.Range(1, 1, 1, outCols.Count).Style.Font.Bold = true;

        int outRow = 2;
        for (int rowIdx = 2; rowIdx <= lastDataRow; rowIdx++)
        {
            if (errorRowSet.Contains(rowIdx) || !mappedRows.TryGetValue(rowIdx, out var cells)) continue;
            for (int c = 0; c < cells.Length; c++)
            {
                var v = cells[c];
                if (v is null) continue;
                // Every column is written as text (leading zeros kept): dates as MM/DD/YYYY, numbers with 2 decimals
                var cell = outWs.Cell(outRow, c + 1);
                var text = v switch
                {
                    DateTime dt => dt.ToString("MM/dd/yyyy", System.Globalization.CultureInfo.InvariantCulture),
                    double nn   => nn.ToString("F2", System.Globalization.CultureInfo.InvariantCulture),
                    _           => v.ToString() ?? string.Empty
                };
                cell.Style.NumberFormat.Format = "@";
                cell.Value = text;
            }
            outRow++;
        }

        outWs.Columns().AdjustToContents();
        using var ms = new MemoryStream();
        outWb.SaveAs(ms);
        return ms.ToArray();
    }

    // ── Rule evaluator ───────────────────────────────────────────────────────
    private static string? EvaluateRule(
        ValidationRule                    rule,
        Dictionary<string, string>        cfg,
        string                            fieldName,
        IXLRow                            row,
        Func<IXLRow, string, string>      getCell,
        int                               dataRow,
        Dictionary<string, HashSet<string>> seenValues)
    {
        switch (rule.RuleType.Trim().ToLowerInvariant())
        {
            // ── required ──────────────────────────────────────────────────
            case "required":
            {
                if (string.IsNullOrEmpty(fieldName)) return null;

                // Support comma-separated multi-field required rules: "SSN, LastName, FirstName"
                var fields = fieldName.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
                foreach (var f in fields)
                {
                    var val = getCell(row, f);
                    if (string.IsNullOrWhiteSpace(val))
                        return $"'{f}' is required but missing or empty";
                }
                return null;
            }

            // ── no_duplicate ──────────────────────────────────────────────
            case "no_duplicate":
            {
                if (string.IsNullOrEmpty(fieldName)) return null;

                var val = getCell(row, fieldName).Replace("-", "").Replace(" ", "");
                if (string.IsNullOrWhiteSpace(val)) return null;

                if (!seenValues.TryGetValue(fieldName, out var seen))
                {
                    seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    seenValues[fieldName] = seen;
                }

                if (!seen.Add(val))
                    return $"Duplicate '{fieldName}': value '{val}' already exists in a previous row";
                return null;
            }

            // ── regex ─────────────────────────────────────────────────────
            case "regex":
            {
                if (string.IsNullOrEmpty(fieldName)) return null;

                var pattern = cfg.GetValueOrDefault("pattern",
                              cfg.GetValueOrDefault("Pattern", "")).Trim();
                if (string.IsNullOrEmpty(pattern)) return null;

                var val = getCell(row, fieldName);
                if (string.IsNullOrWhiteSpace(val)) return null;

                // Strip dashes/spaces from SSN before pattern check
                var testVal = fieldName.Contains("SSN", StringComparison.OrdinalIgnoreCase)
                              ? val.Replace("-", "").Replace(" ", "")
                              : val;

                if (!Regex.IsMatch(testVal, pattern))
                    return $"'{fieldName}' value '{val}' does not match required format";
                return null;
            }

            // ── date_format ───────────────────────────────────────────────
            case "date_format":
            {
                if (string.IsNullOrEmpty(fieldName)) return null;

                var val = getCell(row, fieldName);
                if (string.IsNullOrWhiteSpace(val)) return null;

                if (!TryParseDate(val, out _))
                    return $"'{fieldName}' value '{val}' is not a valid date (expected MM/DD/YYYY)";
                return null;
            }

            // ── range ─────────────────────────────────────────────────────
            case "range":
            {
                if (string.IsNullOrEmpty(fieldName)) return null;

                var val = getCell(row, fieldName);
                if (string.IsNullOrWhiteSpace(val)) return null;
                if (!double.TryParse(val, out double dv)) return null;

                // Config keys are lowercase "min"/"max" (from SerializeRuleConfig)
                if (cfg.TryGetValue("min", out var minStr) &&
                    double.TryParse(minStr, out double minD) && dv < minD)
                    return $"'{fieldName}' value {val} is below minimum {minD}";

                if (cfg.TryGetValue("max", out var maxStr) &&
                    double.TryParse(maxStr, out double maxD) && dv > maxD)
                    return $"'{fieldName}' value {val} is above maximum {maxD}";

                return null;
            }

            // ── formula (conditional required) ────────────────────────────
            // Config: { "fields": "TargetField, WhenField, WhenValue", "expression": "..." }
            // For census use: target is required when condition field equals condition value
            case "formula":
            {
                // Try to parse as "TargetField required when WhenField = WhenValue"
                var targetField = cfg.GetValueOrDefault("TargetField",
                                  cfg.GetValueOrDefault("targetField", "")).Trim();
                var whenField   = cfg.GetValueOrDefault("RequiredWhen",
                                  cfg.GetValueOrDefault("requiredWhen", "")).Trim();
                var whenValue   = cfg.GetValueOrDefault("RequiredWhenValue",
                                  cfg.GetValueOrDefault("requiredWhenValue", "")).Trim();

                if (string.IsNullOrEmpty(targetField) || string.IsNullOrEmpty(whenField))
                    return null;

                var condVal   = getCell(row, whenField);
                if (!string.Equals(condVal, whenValue, StringComparison.OrdinalIgnoreCase))
                    return null;

                var targetVal = getCell(row, targetField);
                bool missing  = string.IsNullOrWhiteSpace(targetVal) ||
                                (IsDateField(targetField) && !TryParseDate(targetVal, out _));
                if (missing)
                    return $"'{targetField}' is required when '{whenField}' = '{whenValue}'";
                return null;
            }

            // ── conditional_required ─────────────────────────────────────────
            // Config: { "field": "TerminationDate", "condition_field": "Status", "condition_value": "T" }
            case "conditional_required":
            {
                var condFieldName = cfg.GetValueOrDefault("condition_field", "").Trim();
                var condVal       = cfg.GetValueOrDefault("condition_value",  "").Trim();

                if (string.IsNullOrEmpty(fieldName) || string.IsNullOrEmpty(condFieldName)) return null;

                var actualCond = getCell(row, condFieldName).Trim();
                if (!string.Equals(actualCond, condVal, StringComparison.OrdinalIgnoreCase))
                    return null;  // condition not met — rule does not apply

                var actual = getCell(row, fieldName).Trim();
                if (string.IsNullOrEmpty(actual))
                {
                    var msg2 = cfg.GetValueOrDefault("message", "");
                    return !string.IsNullOrEmpty(msg2)
                        ? msg2
                        : $"'{fieldName}' is required when '{condFieldName}' is '{condVal}'";
                }
                return null;
            }

            // ── allowed_values ────────────────────────────────────────────────
            // Config: { "field": "Status", "values": "A,T,I" }
            case "allowed_values":
            {
                if (string.IsNullOrEmpty(fieldName)) return null;

                var valuesRaw = cfg.GetValueOrDefault("values", "").Trim();
                if (string.IsNullOrEmpty(valuesRaw)) return null;

                var allowed = valuesRaw.Split(',',
                    StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

                var actual = getCell(row, fieldName).Trim();
                if (string.IsNullOrEmpty(actual)) return null;  // empty field — let required rule handle it

                if (!allowed.Any(v => string.Equals(v, actual, StringComparison.OrdinalIgnoreCase)))
                {
                    var msg2 = cfg.GetValueOrDefault("message", "");
                    return !string.IsNullOrEmpty(msg2)
                        ? msg2
                        : $"'{fieldName}' value '{actual}' is not allowed (allowed: {string.Join(", ", allowed)})";
                }
                return null;
            }

            default:
                return null;
        }
    }

    // ── Scrubbed output ──────────────────────────────────────────────────────
    private static byte[] GenerateScrubbed(
        IXLWorksheet                 ws,
        Func<IXLRow, string, string> getCell,
        HashSet<int>                 errorRowSet,
        int                          lastDataRow,
        string                       sheetName = "Census")
    {
        using var outWb = new XLWorkbook();
        var outWs = outWb.Worksheets.Add(sheetName);

        for (int c = 0; c < OutputHeaders.Length; c++)
            outWs.Cell(1, c + 1).Value = OutputHeaders[c];

        // Bold header
        outWs.Range(1, 1, 1, OutputHeaders.Length).Style.Font.Bold = true;

        int outRow = 2;
        for (int rowIdx = 2; rowIdx <= lastDataRow; rowIdx++)
        {
            if (errorRowSet.Contains(rowIdx)) continue;   // skip rows that failed an error rule

            var row = ws.Row(rowIdx);

            var ssn       = getCell(row, "SSN").Replace("-", "").Replace(" ", "");
            var lastName  = getCell(row, "Last Name").ToUpperInvariant();
            var firstName = getCell(row, "First Name").ToUpperInvariant();
            double? dob   = FormatDateToSerial(getCell(row, "Date of Birth"));
            var status    = getCell(row, "Status");
            var empType   = NormalizeEmpType(getCell(row, "Employment Type"));
            double? term  = FormatDateToSerial(getCell(row, "Termination Date"));
            var state     = NormalizeState(getCell(row, "State"));
            var zip       = NormalizeZip(getCell(row, "Zip Code"));
            var (sal,pay) = NormalizeSalary(getCell(row, "Salary"), getCell(row, "Salary Type"));

            var r = outWs.Row(outRow);
            r.Cell(1).Value  = ssn;
            r.Cell(2).Value  = lastName;
            r.Cell(3).Value  = firstName;
            if (dob.HasValue)  r.Cell(4).Value  = dob.Value;
            r.Cell(5).Value  = status;
            r.Cell(6).Value  = empType;
            if (term.HasValue) r.Cell(7).Value  = term.Value;
            r.Cell(8).Value  = state;
            r.Cell(9).Value  = zip;
            if (sal.HasValue)  r.Cell(10).Value = sal.Value;
            if (pay.HasValue)  r.Cell(11).Value = pay.Value;

            outRow++;
        }

        outWs.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        outWb.SaveAs(ms);
        return ms.ToArray();
    }

    // ── Error report ─────────────────────────────────────────────────────────
    private static byte[] GenerateErrorReport(
        IXLWorksheet                 ws,
        Func<IXLRow, string, string> getCell,
        List<ProcessingError>        errors,
        int                          lastDataRow)
    {
        using var outWb = new XLWorkbook();
        var outWs = outWb.Worksheets.Add("Errors");

        // Header
        outWs.Cell(1, 1).Value = "Row No";
        outWs.Cell(1, 2).Value = "Employee Name";
        outWs.Cell(1, 3).Value = "SSN";
        outWs.Cell(1, 4).Value = "Field";
        outWs.Cell(1, 5).Value = "Severity";
        outWs.Cell(1, 6).Value = "Rule";
        outWs.Cell(1, 7).Value = "Error Message";

        var hdr = outWs.Range(1, 1, 1, 7);
        hdr.Style.Font.Bold              = true;
        hdr.Style.Fill.BackgroundColor   = XLColor.FromHtml("#2C3E50");
        hdr.Style.Font.FontColor         = XLColor.White;

        int outRow = 2;
        foreach (var err in errors.OrderBy(e => e.Row).ThenBy(e => e.RuleCode))
        {
            int srcRowIdx = err.Row + 1;   // sheet row (header = 1, data starts at 2)
            string ssn = string.Empty;
            if (srcRowIdx >= 2 && srcRowIdx <= lastDataRow)
                ssn = getCell(ws.Row(srcRowIdx), "SSN").Replace("-", "").Replace(" ", "");

            outWs.Cell(outRow, 1).Value = err.Row;
            outWs.Cell(outRow, 2).Value = err.Employee;
            outWs.Cell(outRow, 3).Value = ssn;
            outWs.Cell(outRow, 4).Value = err.Field;
            outWs.Cell(outRow, 5).Value = err.Severity;
            outWs.Cell(outRow, 6).Value = err.RuleCode;
            outWs.Cell(outRow, 7).Value = err.Message;

            var rowRange = outWs.Range(outRow, 1, outRow, 7);
            rowRange.Style.Fill.BackgroundColor = err.Severity == "Error"
                ? XLColor.FromHtml("#FDECEA")
                : XLColor.FromHtml("#FFF8E1");

            outRow++;
        }

        // ── Second sheet: the original source rows that have issues ───────────────
        var badWs = outWb.Worksheets.Add("Rows With Issues");
        int srcCols = ws.Row(1).LastCellUsed()?.Address.ColumnNumber ?? 0;
        badWs.Cell(1, 1).Value = "Row No";
        badWs.Cell(1, 2).Value = "Result";
        badWs.Cell(1, 3).Value = "Issues";
        for (int c = 1; c <= srcCols; c++) badWs.Cell(1, c + 3).Value = SafeCellText(ws.Cell(1, c));
        var bh = badWs.Range(1, 1, 1, srcCols + 3);
        bh.Style.Font.Bold = true;
        bh.Style.Fill.BackgroundColor = XLColor.FromHtml("#2C3E50");
        bh.Style.Font.FontColor = XLColor.White;

        int badRow = 2;
        foreach (var grp in errors.GroupBy(e => e.Row).OrderBy(g => g.Key))
        {
            int srcRowIdx = grp.Key + 1;
            if (srcRowIdx < 2 || srcRowIdx > lastDataRow) continue;
            bool isErr = grp.Any(e => e.Severity == "Error");
            badWs.Cell(badRow, 1).Value = grp.Key;
            badWs.Cell(badRow, 2).Value = isErr ? "Rejected" : "Passed with warnings";
            badWs.Cell(badRow, 3).Value = string.Join(" | ", grp.Select(e => $"{e.RuleCode}: {e.Message}"));
            for (int c = 1; c <= srcCols; c++)
                badWs.Cell(badRow, c + 3).Value = SafeCellText(ws.Cell(srcRowIdx, c));
            badWs.Range(badRow, 1, badRow, srcCols + 3).Style.Fill.BackgroundColor =
                isErr ? XLColor.FromHtml("#FDECEA") : XLColor.FromHtml("#FFF8E1");
            badRow++;
        }
        badWs.Columns().AdjustToContents();

        outWs.Columns().AdjustToContents();

        using var ms = new MemoryStream();
        outWb.SaveAs(ms);
        return ms.ToArray();
    }

    // Reads a cell as text. A date-formatted cell holding a number that is not a valid date
    // (e.g. 0, a negative number or a huge number) makes ClosedXML throw "Not a legal OleAut date";
    // in that case the cell is read as a plain number so the value reaches the validation rules
    // (and gets reported as an invalid date) instead of failing the whole file.
    private static string SafeCellText(IXLCell cell, bool trim = true)
    {
        string text;
        try { text = trim ? cell.GetString() : cell.GetFormattedString(); }
        catch (Exception ex) when (ex is ArgumentException || ex is FormatException || ex is InvalidCastException || ex is OverflowException)
        {
            try
            {
                cell.Style.NumberFormat.Format = "General";   // in-memory copy only; the uploaded file is not changed
                text = cell.GetString();
            }
            catch { text = string.Empty; }
        }
        return trim ? text.Trim() : text;
    }

    // ── Transformation helpers ───────────────────────────────────────────────

    private static double? FormatDateToSerial(string raw) =>
        string.IsNullOrWhiteSpace(raw) ? null :
        TryParseDate(raw, out DateTime dt) ? dt.ToOADate() : null;

    private static bool TryParseDate(string raw, out DateTime result)
    {
        var formats = new[]
        {
            "M/d/yyyy","MM/dd/yyyy","yyyy-MM-dd","M-d-yyyy",
            "MM-dd-yyyy","d/M/yyyy","yyyy/MM/dd"
        };
        return DateTime.TryParseExact(raw, formats,
                   System.Globalization.CultureInfo.InvariantCulture,
                   System.Globalization.DateTimeStyles.None, out result)
               || DateTime.TryParse(raw,
                   System.Globalization.CultureInfo.InvariantCulture,
                   System.Globalization.DateTimeStyles.None, out result);
    }

    private static bool IsDateField(string f) =>
        f.Contains("date", StringComparison.OrdinalIgnoreCase) ||
        f.Contains("dob",  StringComparison.OrdinalIgnoreCase);

    private static string NormalizeState(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return raw;
        return StateCodes.TryGetValue(raw.Trim(), out var code) ? code : raw;
    }

    private static string NormalizeZip(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return raw;
        var digits = Regex.Replace(raw, @"[^\d]", "");
        return digits.Length >= 5 ? digits[..5] : raw;
    }

    private static string NormalizeEmpType(string raw) =>
        raw.Trim().ToLowerInvariant() switch
        {
            "full-time" or "full time" or "fulltime" or "ft" => "FT",
            "part-time" or "part time" or "parttime" or "pt" => "PT",
            _ => raw
        };

    private static (double? salary, int? payPeriods) NormalizeSalary(string raw, string salaryType)
    {
        // Strip currency symbols and commas before parsing
        var cleaned = Regex.Replace(raw, @"[,$£€]", "").Trim();
        if (!double.TryParse(cleaned, out double amount)) return (null, null);

        return salaryType.Trim().ToLowerInvariant() switch
        {
            "hourly"                  => (Math.Round(amount * 2080, 2), 26),
            "biweekly" or "bi-weekly" => (Math.Round(amount * 26,   2), 26),
            "annual"   or "yearly"    => (Math.Round(amount,         2), 26),
            _                         => (null, null)
        };
    }

    private static string BuildEmployeeName(string firstName, string lastName)
    {
        var parts = new[] { lastName, firstName }
                    .Where(p => !string.IsNullOrWhiteSpace(p))
                    .ToArray();
        return parts.Length > 0 ? string.Join(", ", parts) : "(Unknown)";
    }

    private static Dictionary<string, string> ParseConfig(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json)
                   ?? new Dictionary<string, string>();
        }
        catch { return new Dictionary<string, string>(); }
    }
}
