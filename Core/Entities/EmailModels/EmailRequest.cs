using System.ComponentModel.DataAnnotations;

namespace Core.Entities.EmailModels
{
    // Request shape is unchanged ({ subject, body }) so existing frontends keep working.
    public class EmailRequest
    {
        [Required(AllowEmptyStrings = false)]
        [StringLength(MailInput.MaxSubjectLength)]
        public string? Subject { get; set; }

        [Required(AllowEmptyStrings = false)]
        [StringLength(MailInput.MaxBodyLength)]
        public string? Body { get; set; }
    }
}
