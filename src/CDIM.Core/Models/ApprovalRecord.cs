namespace CDIM.Core.Models;

public class ApprovalRecord
{
    public int      ApprovalId    { get; set; }
    public int      FileRunId     { get; set; }
    public string?  ReviewedBy    { get; set; }
    public string?  Decision      { get; set; }   // Approved | Rejected
    public string?  RejectReason  { get; set; }
    public DateTime? ReviewedAt   { get; set; }
    public DateTime  CreatedAt    { get; set; }
}
