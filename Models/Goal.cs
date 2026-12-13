using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;

namespace GastoGuru.Models;

// Something the user wants to buy, like a laptop or a motorbike.
public class Goal
{
    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;
    public IdentityUser? User { get; set; }

    [Required, MaxLength(60)]
    public string Name { get; set; } = string.Empty;

    [Column(TypeName = "decimal(18,2)")]
    public decimal Price { get; set; }

    // "Cash" or "Installment"
    [MaxLength(12)]
    public string PaymentType { get; set; } = "Cash";

    [Column(TypeName = "decimal(18,2)")]
    public decimal DownPayment { get; set; }

    public int InstallmentMonths { get; set; } = 12;

    // Add-on interest per year in percent (0 for 0% promos)
    [Column(TypeName = "decimal(5,2)")]
    public decimal InterestRatePerYear { get; set; }

    [Column(TypeName = "decimal(18,2)")]
    public decimal SavedSoFar { get; set; }

    // 1 = high, 2 = normal, 3 = low
    public int Priority { get; set; } = 2;

    // Optional date the user wants to finish saving by.
    public DateTime? TargetDate { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
