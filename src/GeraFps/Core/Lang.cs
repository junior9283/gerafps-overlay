using System.Globalization;
using System.Windows.Markup;

namespace GeraFps.Core;

/// <summary>Localização mínima: português quando o Windows está em português, inglês nos demais.</summary>
public static class L
{
    public static bool IsPortuguese { get; } =CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "pt";

    public static string T(string pt, string en) => IsPortuguese ? pt : en;
}

/// <summary>Uso no XAML: <c>Text="{core:T Pt='Salvar', En='Save'}"</c>.</summary>
public sealed class TExtension : MarkupExtension
{
    public string Pt { get; set; } = "";
    public string En { get; set; } = "";

    public override object ProvideValue(IServiceProvider serviceProvider) => L.T(Pt, En);
}
