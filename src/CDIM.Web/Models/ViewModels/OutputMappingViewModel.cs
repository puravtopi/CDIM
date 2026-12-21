namespace CDIM.Web.Models.ViewModels;

public class OutputColumnsIndexViewModel
{
    public int    ClientPackageId { get; set; }
    public string PackageName     { get; set; } = string.Empty;
    public string ClientName      { get; set; } = string.Empty;
    public List<OutputColumnRowViewModel> Columns { get; set; } = new();
}

public class OutputColumnRowViewModel
{
    public int    OutputColumnId   { get; set; }
    public int    SortOrder        { get; set; }
    public string OutputColumnName { get; set; } = string.Empty;
    public string ColumnType       { get; set; } = "Text";
    public string SourceField      { get; set; } = string.Empty;

    /// <summary>Rule keys of active validation rules attached to this column.</summary>
    public List<string> Checks          { get; set; } = new();
    /// <summary>Conversion step labels saved from the Mapping editor.</summary>
    public List<string> ConversionSteps { get; set; } = new();
}

public class OutputColumnEditViewModel
{
    public int    OutputColumnId   { get; set; }
    public int    ClientPackageId  { get; set; }
    public string OutputColumnName { get; set; } = string.Empty;
    public string ColumnType       { get; set; } = "Text";
    public string SourceField      { get; set; } = string.Empty;
    public int    SortOrder        { get; set; }

    /// <summary>Source column names for the Source Field dropdown.</summary>
    public List<string> SourceFieldOptions { get; set; } = new();
}

// ── Output & Mapping editor (branches / conditions / steps) ───────────────

public class OutputColumnMappingViewModel
{
    public int    OutputColumnId   { get; set; }
    public int    ClientPackageId  { get; set; }
    public string OutputColumnName { get; set; } = string.Empty;
    public string ColumnType       { get; set; } = "Text";
    public string SourceField      { get; set; } = string.Empty;

    /// <summary>Source columns offered in the condition / output dropdowns.</summary>
    public List<MappingSourceColumn> SourceColumns { get; set; } = new();

    /// <summary>JSON stored in PackageOutputColumns.ConversionConfig.</summary>
    public string ConfigJson { get; set; } = "{}";
}

public class MappingSourceColumn
{
    public string Name     { get; set; } = string.Empty;
    public string DataType { get; set; } = "String";
}
