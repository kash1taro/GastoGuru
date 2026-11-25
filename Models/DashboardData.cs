namespace GastoGuru.Models;

public class DashboardData
{
    public string DisplayName { get; set; } = string.Empty;
    public decimal MonthTotal { get; set; }
    public decimal MonthlyAllowance { get; set; }
    public decimal SavingsGoal { get; set; }
    public decimal RemainingBudget { get; set; }
    public bool HasAllowance { get; set; }
}