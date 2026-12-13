using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;

namespace GastoGuru.Models;

public class UserProfile
{
    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;
    public IdentityUser? User { get; set; }

    [MaxLength(60)]
    public string DisplayName { get; set; } = string.Empty;

    // Amount received EACH payout (per day, week, cutoff or month, see AllowanceFrequency)
    [Column(TypeName = "decimal(18,2)")]
    public decimal MonthlyAllowance { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal SavingsGoal { get; set; }

    // Daily, Weekly, SemiMonth (twice a month / kinsenas) or Monthly
    [MaxLength(10)]
    public string AllowanceFrequency { get; set; } = "Monthly";

    // Monthly: day of the month (1 to 28). Weekly: day of the week (0 = Sunday to 6 = Saturday).
    public int ResetDay { get; set; } = 1;

    // "Allowance" or "Salary"
    [MaxLength(10)]
    public string IncomeType { get; set; } = "Allowance";

    // False until the user finishes the first-time setup
    public bool OnboardingDone { get; set; }
}