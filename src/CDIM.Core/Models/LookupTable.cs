namespace CDIM.Core.Models;

/// <summary>A value-translation table used by the "Lookup table" output of a column mapping.</summary>
public class LookupTable
{
    public int      LookupTableId   { get; set; }
    public int      ClientPackageId { get; set; }
    public string   TableName       { get; set; } = string.Empty;
    public DateTime CreatedAt       { get; set; }
    public DateTime UpdatedAt       { get; set; }

    /// <summary>Number of rows (filled by the list query).</summary>
    public int ValueCount { get; set; }

    public List<LookupTableValue> Values { get; set; } = new();
}

public class LookupTableValue
{
    public int    LookupTableValueId { get; set; }
    public int    LookupTableId      { get; set; }
    /// <summary>Value as it appears in the inbound file.</summary>
    public string FileValue          { get; set; } = string.Empty;
    /// <summary>Value written to the output file.</summary>
    public string OutputValue        { get; set; } = string.Empty;
    public int    SortOrder          { get; set; }
}
