namespace ClinicManagement.Domain.Entities;

public class ClinicClosedDay
{
    public long Id { get; set; }
    public DateOnly ClosedDate { get; set; }
    public string Reason { get; set; } = string.Empty;
    public Guid CreatedByUserId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
