using System.IO;
using ASB.Application;
using ASB.Infrastructure;
using ASB.UI.Localization;

namespace ASB.UI.Services
{
    /// <summary>
    /// Explains errors to the user: what happened and what helps.
    /// </summary>
    public static class Problems
    {
        public static string Describe(Texts texts, LibraryFileException ex)
        {
            var file = Path.GetFileName(ex.Path);
            return ex.Problem switch
            {
                LibraryFileProblem.NotFound => texts["O arquivo “{0}” não foi encontrado. Talvez ele tenha sido movido ou renomeado.", ex.Path],
                LibraryFileProblem.NotReadable => texts["Não foi possível ler “{0}”. Feche outros programas que usam o arquivo e tente de novo.", file],
                LibraryFileProblem.Empty => texts["O arquivo “{0}” está vazio. Um backup pode estar na pasta “backups”.", file],
                LibraryFileProblem.NotALibrary => texts["“{0}” não é uma biblioteca do ARK Smart Breeding ou está danificado.", file],
                LibraryFileProblem.NewerFormat => texts["“{0}” foi criado por uma versão mais nova do aplicativo.", file],
                LibraryFileProblem.OldXmlFormat => texts["“{0}” usa um formato antigo. Abra e salve o arquivo uma vez no ARK Smart Breeding original.", file],
                LibraryFileProblem.ChangedByOther => texts["Outro programa alterou “{0}” depois que ele foi aberto aqui.", file],
                LibraryFileProblem.NotWritable => texts["Não foi possível gravar “{0}”. Verifique se há espaço no disco e se a pasta permite gravação.", file],
                _ => texts["O arquivo gravado não passou na conferência, por isso “{0}” foi mantido como estava.", file]
            };
        }

        public static string Describe(Texts texts, ImportResult result, string path)
        {
            var file = Path.GetFileName(path);
            return result.Problem switch
            {
                ImportProblem.UnknownSpecies => texts["A espécie de “{0}” não é conhecida. Em Configurações, “Jogo e mods”, baixe os valores novos do jogo ou ative o mod da criatura.", file],
                ImportProblem.NotACreature => texts["“{0}” não é uma criatura exportada pelo jogo.", file],
                _ => texts["Não foi possível ler “{0}”. Exporte a criatura de novo no jogo.", file]
            };
        }
    }
}
