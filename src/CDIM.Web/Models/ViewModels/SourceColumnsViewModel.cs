namespace CDIM.Web.Models.ViewModels;

public class SourceColumnsIndexViewModel
{
    public int    ClientPackageId { get; set; }
    public string PackageName     { get; set; } = string.Empty;
    public string ClientName      { get; set; } = string.Empty;
    public List<SourceFieldRowViewModel> Fields { get; set; } = new();
}

public class SourceFieldRowViewModel
{
    public int     FieldId        { get; set; }
    public int     SortOrder      { get; set; }
    public string  FieldName      { get; set; } = string.Empty;
    public string  VariableName   { get; set; } = string.Empty;  // {src.FieldName}
    public string  DataType       { get; set; } = "Text";
    public bool    IsRequired     { get; set; }
    public int?    MaxLength      { get; set; }
    public string? FormatPattern  { get; set; }
}

public class SourceFieldEditViewModel
{
    public int     FieldId         { get; set; }
    public int     ClientPackageId { get; set; }
    public string  FieldName       { get; set; } = string.Empty;
    public string  DataType        { get; set; } = "Text";
    public bool    IsRequired      { get; set; }
    public int?    MaxLength       { get; set; }
    public string? FormatPattern   { get; set; }
    public int     SortOrder       { get; set; }
}
