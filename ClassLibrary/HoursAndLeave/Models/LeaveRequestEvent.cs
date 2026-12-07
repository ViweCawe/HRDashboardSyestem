namespace ClassLibrary.HoursAndLeave.Models;

public sealed class LeaveRequestEvent
{
    public string Status { get; set; } = "";
    public string Actor { get; set; } = "";
    public DateTime OccurredOn { get; set; }
    public string? Note { get; set; }
}
