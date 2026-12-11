using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace ExpenseTracker.Models.Entities
{
    public class AccountReconciliation
    {
        public int Id { get; set; }

        [Required]
        public int AccountId { get; set; }
        public Account Account { get; set; } = null!;

        [Required]
        [Column(TypeName = "decimal(18,2)")]
        public decimal CalculatedBalance { get; set; }

        [Required]
        [Column(TypeName = "decimal(18,2)")]
        public decimal ActualBalance { get; set; }

        [Required]
        [Column(TypeName = "decimal(18,2)")]
        public decimal Adjustment { get; set; }

        [Required]
        [StringLength(250)]
        public string Reason { get; set; } = string.Empty;

        [Required]
        public string UserId { get; set; } = string.Empty;

        public DateTime CreatedOn { get; set; } = DateTime.Now;
    }
}
