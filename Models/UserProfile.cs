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

    [Column(TypeName = "decimal(18,2)")]
    public decimal MonthlyAllowance { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal SavingsGoal { get; set; }
}