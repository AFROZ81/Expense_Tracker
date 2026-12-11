using System.ComponentModel.DataAnnotations;

namespace ExpenseTracker.Models.Entities
{
    public class TransactionImportBatch
    {
        public Guid Id { get; set; } = Guid.NewGuid();

        [Required]
        [StringLength(10)]
        public string Type { get; set; } = string.Empty;

        public int ImportedCount { get; set; }
        public DateTime CreatedOn { get; set; } = DateTime.Now;
        public DateTime? UndoneOn { get; set; }

        [Required]
        public string UserId { get; set; } = string.Empty;
    }
}
