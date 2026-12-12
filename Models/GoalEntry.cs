using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace GastoGuru.Models;

// One change to the money saved for a goal: positive = added, negative = withdrawn.
// UserId is a plain column (no second foreign key), so deleting a user still cascades only through Goals.
public class GoalEntry
{
    public int Id { get; set; }

    public int GoalId { get; set; }
    public Goal? Goal { get; set; }

    [Required]
    public string UserId { get; set; } = string.Empty;

    [Column(TypeName = "decimal(18,2)")]
    public decimal Amount { get; set; }

    // Optional reason, mostly for withdrawals ("phone repair")
    [MaxLength(60)]
    public string? Note { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.Now;
}
