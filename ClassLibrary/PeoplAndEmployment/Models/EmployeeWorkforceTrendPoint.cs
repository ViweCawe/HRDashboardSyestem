namespace ClassLibrary.PeoplAndEmployment.Models;

public sealed class EmployeeWorkforceTrendPoint
{
    public DateTime Month { get; set; }
    public int? People { get; set; }
    public int? ActivePeople { get; set; }
}
