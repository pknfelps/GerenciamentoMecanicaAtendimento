namespace GerenciamentoMecanicaAtendimento.Tests;

public sealed class BranchProtectionVerificationTests
{
    [Test]
    public void RequiredCheckShouldBlockMergeWhenTestsFail()
    {
        Assert.Fail("Falha intencional para comprovar a proteção da main na REQ-08-04.");
    }
}
