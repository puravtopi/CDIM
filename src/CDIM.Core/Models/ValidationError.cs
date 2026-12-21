namespace CDIM.Core.Models;

public class ValidationError
{
    public int     ErrorId    { get; set; }
    public int     FileRunId  { get; set; }
    public int     RowNumber  { get; set; }
    public string  Severity   { get; set; } = "Error";   // Error | Warning
    public string? FieldName  { get; set; }
    public string  Message    { get; set; } = string.Empty;
    public string? Detail     { get; set; }
    public string? RuleCode   { get; set; }
}
