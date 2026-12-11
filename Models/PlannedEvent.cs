using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;

namespace GastoGuru.Models;

// A need that comes back every year, like school supplies at the start of the school year.
public class PlannedEvent
{
    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;
    public IdentityUser? User { get; set; }

    [Required, MaxLength(60)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(50)]
    public string CategoryName { get; set; } = "Others";

    // 1 = January ... 12 = December
    public int Month { get; set; } = 8;

    [Column(TypeName = "decimal(18,2)")]
    public decimal EstimatedAmount { get; set; }
}
