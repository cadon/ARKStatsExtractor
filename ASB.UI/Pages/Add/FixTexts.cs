using ASB.Application;
using ASB.UI.Localization;

namespace ASB.UI.Pages.Add
{
    /// <summary>
    /// Describes a change that makes the values possible.
    /// </summary>
    internal static class FixTexts
    {
        public static string Cause(Texts texts, ExtractionFix fix) => fix switch
        {
            ExtractionFix.OfficialMultipliers or ExtractionFix.SinglePlayer => texts["Os multiplicadores do servidor estão diferentes."],
            ExtractionFix.UnknownEffectiveness => texts["A eficácia da domesticação não combina com os valores."],
            _ => texts["A origem da criatura parece ser outra."]
        };

        public static string Explanation(Texts texts, ExtractionFix fix) => fix switch
        {
            ExtractionFix.OfficialMultipliers => texts["Com os multiplicadores oficiais, os valores fazem sentido. Sua configuração não será alterada."],
            ExtractionFix.SinglePlayer => texts["Com a opção de jogo individual trocada, os valores fazem sentido. Sua configuração não será alterada."],
            ExtractionFix.OriginWild => texts["Como selvagem, os valores fazem sentido."],
            ExtractionFix.OriginTamed => texts["Como domada, os valores fazem sentido."],
            ExtractionFix.OriginBred => texts["Como criada por você, os valores fazem sentido."],
            _ => texts["Sem essa informação, os valores fazem sentido."]
        };

        public static string Action(Texts texts, ExtractionFix fix) => fix switch
        {
            ExtractionFix.OfficialMultipliers => texts["Usar os oficiais"],
            ExtractionFix.SinglePlayer => texts["Trocar jogo individual"],
            ExtractionFix.OriginWild => texts["Usar como selvagem"],
            ExtractionFix.OriginTamed => texts["Usar como domada"],
            ExtractionFix.OriginBred => texts["Usar como criada"],
            _ => texts["Calcular sem a eficácia"]
        };

        public static string Applied(Texts texts, ExtractionFix fix) => fix switch
        {
            ExtractionFix.OfficialMultipliers => texts["Resultado calculado com os multiplicadores oficiais."],
            ExtractionFix.SinglePlayer => texts["Resultado calculado com a opção de jogo individual trocada."],
            ExtractionFix.UnknownEffectiveness => texts["Resultado calculado sem a eficácia informada."],
            _ => texts["Resultado calculado com outra origem."]
        };
    }
}
