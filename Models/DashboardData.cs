namespace GastoGuru.Models;

public class DashboardData
{
    public string DisplayName { get; set; } = string.Empty;
    public decimal MonthTotal { get; set; }
    public string SpentLabel { get; set; } = "Spent this month";
    public string ResetText { get; set; } = string.Empty;
    public decimal MonthlyAllowance { get; set; }
    public decimal SavingsGoal { get; set; }
    public decimal RemainingBudget { get; set; }
    public decimal DailyAverage { get; set; }
    public bool HasAllowance { get; set; }

    // Money put into goals this period (minus money taken back)
    public decimal GoalSaved { get; set; }
}
