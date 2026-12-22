using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace CognitiveLoad.Infrastructure.Security;

public interface IAccountMail
{
	/// <summary>
	/// Надсилає підготовлене повідомлення.
	/// </summary>
	Task SendAsync(string email, string subject, string body);
}

public sealed class AccountMail(IConfiguration config, IHostEnvironment environment) : IAccountMail
{

	#region Публічні методи

	/// <summary>
	/// Надсилає підготовлене повідомлення.
	/// </summary>
	public async Task SendAsync(string email, string subject, string body)
	{
		using var message = new MailMessage(config["Mail:From"] ?? "research@localhost", email, subject, body);
		message.IsBodyHtml = true;
		message.BodyEncoding = System.Text.Encoding.UTF8;
		message.SubjectEncoding = System.Text.Encoding.UTF8;
		using var smtp = new SmtpClient();
		var transport = config["Mail:Transport"];
		if (transport is not null && !string.Equals(transport, "Smtp", StringComparison.OrdinalIgnoreCase)
			&& !string.Equals(transport,
			"Pickup", StringComparison.OrdinalIgnoreCase))
		{
			throw new InvalidOperationException("Mail:Transport must be Smtp or Pickup.");
		}

		var usePickup = string.Equals(transport, "Pickup", StringComparison.OrdinalIgnoreCase)
			|| (transport is null && (environment.IsDevelopment() || environment.IsEnvironment("Testing")));
		if (usePickup)
		{
			var path = Path.GetFullPath(config["Mail:PickupDirectory"] ?? "mail-drop");
			Directory.CreateDirectory(path);
			smtp.DeliveryMethod = SmtpDeliveryMethod.SpecifiedPickupDirectory;
			smtp.PickupDirectoryLocation = path;
		}
		else
		{
			smtp.Host = config["Mail:Host"] ?? throw new InvalidOperationException("Mail:Host is required.");
			smtp.Port = config.GetValue("Mail:Port", 587);
			smtp.EnableSsl = true;
			smtp.Credentials = new NetworkCredential(config["Mail:Username"], config["Mail:Password"]);
		}

		await smtp.SendMailAsync(message);
	}

	#endregion
}
