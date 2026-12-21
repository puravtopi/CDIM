namespace CDIM.Core.Models;

public class SourceField
{
    public int      FieldId         { get; set; }
    public int      ClientPackageId { get; set; }
    public string   FieldName       { get; set; } = string.Empty;

    /// <summary>String | Date | Number | Boolean</summary>
    public string   DataType        { get; set; } = "String";

    /// <summary>True when this field must be non-empty in every inbound row.</summary>
    public bool     IsRequired      { get; set; }

    /// <summary>Maximum character length; null means unlimited.</summary>
    public int?     MaxLength       { get; set; }

    /// <summary>Regex or display-format hint (e.g. MM/DD/YYYY).</summary>
    public string?  FormatPattern   { get; set; }

    public int      SortOrder       { get; set; }
    public DateTime CreatedAt       { get; set; }
    public DateTime UpdatedAt       { get; set; }
}
