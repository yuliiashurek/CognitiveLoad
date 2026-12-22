using System.Net;

namespace CognitiveLoad.Infrastructure.Security;

public static class AccountEmailTemplate
{

	#region Публічні методи

	/// <summary>
	/// Обробляє операцію «Information» для облікового запису.
	/// </summary>
	public static string Information(string title, string description, string note)
	{
		return Create(title, description, "", "", note);
	}

	/// <summary>
	/// Створює новий об'єкт облікового запису.
	/// </summary>
	public static string Create(string title, string description, string action, string url, string note)
	{
		var actionHtml = string.IsNullOrEmpty(url) ? "" : $"<a href=\"{CreateE(url)}\" style=\"display:inline-block;background:#b45309;color:#ffffff;text-decoration:none;font-weight:bold;padding:14px 22px;border-radius:9px\">{CreateE(action)}</a>";
		var fallbackHtml = string.IsNullOrEmpty(url) ? "" : $"<hr style=\"border:0;border-top:1px solid #e7e1d9;margin:24px 0\"><p style=\"font-size:12px;color:#78716c\">Якщо кнопка не відкривається, скопіюйте це посилання у браузер</p><p style=\"font-size:12px;word-break:break-all\"><a href=\"{CreateE(url)}\" style=\"color:#7c2d12\">{CreateE(url)}</a></p>";
		return $"""
            <!doctype html><html lang="uk"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"></head>
            <body style="margin:0;background:#f7f5f2;color:#292524;font-family:Arial,sans-serif">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:#f7f5f2;padding:40px 16px"><tr><td align="center">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:560px;background:#ffffff;border:1px solid #e7e1d9;border-radius:16px;overflow:hidden">
            <tr><td style="padding:24px 32px;background:#211d1a;color:#ffffff"><span style="display:inline-block;background:#b45309;border-radius:10px;padding:10px;font-weight:bold;margin-right:12px">CL</span><strong style="font-size:20px">CognitiveLoad</strong></td></tr>
            <tr><td style="padding:32px"><p style="margin:0 0 12px;color:#b45309;font-size:12px;letter-spacing:2px">ДОСЛІДНИЦЬКЕ СЕРЕДОВИЩЕ</p>
            <h1 style="margin:0 0 20px;font-size:26px;line-height:1.25">{CreateE(title)}</h1>
            <p style="margin:0 0 28px;line-height:1.7;color:#57534e">{CreateE(description)}</p>
            {actionHtml}
            <p style="margin:28px 0 0;font-size:13px;line-height:1.7;color:#78716c">{CreateE(note)}</p>
            {fallbackHtml}</td></tr>
            </table><p style="font-size:12px;color:#78716c">CognitiveLoad · Участь у дослідженнях</p>
            </td></tr></table></body></html>
            """;
	}

	#endregion


	#region Приватні методи

	private static string CreateE(string value)
	{
		return WebUtility.HtmlEncode(value);
	}

	#endregion
}
