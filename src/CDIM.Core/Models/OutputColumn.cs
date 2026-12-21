namespace CDIM.Core.Models;

public class OutputColumn
{
    public int      OutputColumnId   { get; set; }
    public int      ClientPackageId  { get; set; }
    public int      SortOrder        { get; set; }
    public string   OutputColumnName { get; set; } = string.Empty;
    /// <summary>Text | Date | Number | Boolean | Lookup</summary>
    public string   ColumnType       { get; set; } = "Text";
    /// <summary>Source field name from the inbound file</summary>
    public string   SourceField      { get; set; } = string.Empty;
    /// <summary>JSON blob holding mapping/conversion steps</summary>
    public string   ConversionConfig { get; set; } = "{}";
    public bool     IsActive         { get; set; } = true;
    public DateTime CreatedAt        { get; set; }
    public DateTime UpdatedAt        { get; set; }

    // Populated via JOIN
    public string PackageName { get; set; } = string.Empty;
    public string ClientName  { get; set; } = string.Empty;
}
