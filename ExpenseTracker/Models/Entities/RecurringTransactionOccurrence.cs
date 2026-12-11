using System.ComponentModel.DataAnnotations;

namespace ExpenseTracker.Models.Entities
{
    public class RecurringTransactionOccurrence
    {
        public int Id { get; set; }

        [Required]
        public int RecurringTransactionId { get; set; }

        public DateTime ScheduledDate { get; set; }

        public DateTime CreatedOn { get; set; } = DateTime.UtcNow;

        public string? UserId { get; set; }
        public virtual ApplicationUser? User { get; set; }
    }
}
