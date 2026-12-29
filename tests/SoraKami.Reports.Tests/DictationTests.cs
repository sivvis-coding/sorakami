using SoraKami.Reports;

namespace SoraKami.Reports.Tests;

public class DictationTests
{
    [Theory]
    [InlineData("Apunta una sugerencia.", ReportKind.Idea, "")]
    [InlineData("Apunta un fallo.", ReportKind.Bug, "")]
    [InlineData("Oye, apúntame una idea, por favor.", ReportKind.Idea, "")]
    [InlineData("¿Puedes apuntar un fallo?", ReportKind.Bug, "")]
    [InlineData("Apunta un fayo", ReportKind.Bug, "")]
    [InlineData("Apunta un fallo: el mapa no carga.", ReportKind.Bug, "El mapa no carga.")]
    [InlineData("Anota otro error, que el panel no se cierra.", ReportKind.Bug, "El panel no se cierra.")]
    [InlineData("Apunta como sugerencia que los botones sean más grandes, por favor.", ReportKind.Idea, "Los botones sean más grandes")]
    [InlineData("Apunta una mejora. Ponle un modo noche. Y otro de día.", ReportKind.Idea, "Ponle un modo noche. Y otro de día.")]
    public void Knows_what_to_note(string heard, ReportKind kind, string text) => Assert.Equal((kind, text), Dictation.Read(heard));

    [Theory]
    [InlineData("No apuntes un fallo.")] [InlineData("¿Dónde se apunta un fallo?")] [InlineData("Apunta a la cabeza.")] [InlineData("Dame una sugerencia.")] [InlineData("Ponlo a 40.")]
    [InlineData("¿Tienes alguna idea?")] [InlineData("He visto un fallo.")] [InlineData("")]
    public void The_rest_is_not_to_note(string heard) => Assert.Null(Dictation.Read(heard));
}
