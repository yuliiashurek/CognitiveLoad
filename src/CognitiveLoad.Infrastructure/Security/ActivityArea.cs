namespace CognitiveLoad.Infrastructure.Security;

public sealed class ActivityArea { public string Code { get; set; } = ""; public string Name { get; set; } = ""; }
public static class AccountActivities
{
    public static readonly IReadOnlyDictionary<string, string> Values = new Dictionary<string, string>
    {
        ["it"] = "Інформаційні технології",
        ["education"] = "Освіта та наука",
        ["engineering"] = "Інженерія",
        ["health"] = "Медицина та охорона здоров’я",
        ["finance"] = "Фінанси та економіка",
        ["management"] = "Управління та адміністративна діяльність",
        ["services"] = "Торгівля та послуги",
        ["creative"] = "Творчі професії",
        ["student"] = "Студент/студентка",
        ["other"] = "Інше"
    };
}
