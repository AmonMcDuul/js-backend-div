using Core.Entities.EmailModels;
using Core.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace Api.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class EmailController : ControllerBase
    {
        private readonly IEmailService _emailService;
        private readonly ILogger<EmailController> _logger;

        public EmailController(IEmailService emailService, ILogger<EmailController> logger)
        {
            _emailService = emailService;
            _logger = logger;
        }

        // Keep-alive ping, called on every page view: deliberately NOT rate limited.
        [HttpGet("setalive")]
        public IActionResult SetAlive()
        {
            return Ok();
        }

        // Rate limited in Program.cs (per IP and per day); model validation returns 400.
        [HttpPost("send")]
        [RequestSizeLimit(MailInput.MaxRequestBytes)]
        public async Task<IActionResult> SendEmail([FromBody] EmailRequest request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            try
            {
                await _emailService.SendEmailAsync(request.Subject!, request.Body!);
                return Ok();
            }
            catch (ArgumentException)
            {
                return BadRequest();
            }
            catch (Exception ex)
            {
                // Never log addresses or message content, and never return details.
                var smtpStatus = ex is System.Net.Mail.SmtpException smtp ? smtp.StatusCode.ToString() : "-";
                _logger.LogError("Sending contact mail failed: {ExceptionType} (SMTP status {SmtpStatus})",
                    ex.GetType().Name, smtpStatus);
                return StatusCode(StatusCodes.Status502BadGateway, new { error = "Het bericht kon niet worden verstuurd." });
            }
        }
    }
}
