using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace GastoGuru.Models;

// A monthly spending limit that one user sets for one category.
// No row for a category means "no limit".
[Index(nameof(UserId), nameof(CategoryName), IsUnique = true)]
public class CategoryBudget
{
    public int Id { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;
    public IdentityUser? User { get; set; }

    [Required, MaxLength(50)]
    public string CategoryName { get; set; } = string.Empty;

    [Column(TypeName = "decimal(18,2)")]
    public decimal LimitAmount { get; set; }
}
