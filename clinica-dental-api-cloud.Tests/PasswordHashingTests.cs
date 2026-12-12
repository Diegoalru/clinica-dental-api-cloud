using System.Reflection;
using clinica_dental_api_cloud.Services;
using BCryptNet = BCrypt.Net.BCrypt;

namespace clinica_dental_api_cloud.Tests;

/// <summary>
/// Hash de las contraseñas que define el administrador, y helpers de búsqueda con LIKE.
/// </summary>
public class PasswordHashingTests
{
    [Fact]
    public void Hash_SeVerificaConBcrypt()
    {
        var hash = PasswordHashing.Hash("Nueva2026x");

        Assert.True(BCryptNet.Verify("Nueva2026x", hash));
        Assert.False(BCryptNet.Verify("Otra2026x", hash));
    }

    [Fact]
    public void Hash_UsaElFactorDeLaClase()
    {
        // $2a$11$... : el tercer segmento es el factor
        Assert.Equal(PasswordHashing.WorkFactor.ToString("00"), PasswordHashing.Hash("Nueva2026x").Split('$')[2]);
    }

    [Fact]
    public void Factor_IgualAlDeAuthService()
    {
        // Evita que los dos factores se separen; se puede borrar cuando AuthService use PasswordHashing
        var field = typeof(AuthService).GetField("BcryptWorkFactor", BindingFlags.NonPublic | BindingFlags.Static);

        Assert.NotNull(field);
        Assert.Equal(PasswordHashing.WorkFactor, field.GetRawConstantValue());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Like_TextoVacio_EsNull(string? text)
    {
        Assert.Null(LikePatterns.Contains(text));
    }

    [Theory]
    [InlineData(" mora ", "%mora%")]
    [InlineData("100%", @"%100\%%")]
    [InlineData("ana_m", @"%ana\_m%")]
    [InlineData(@"a\b", @"%a\\b%")]
    public void Like_EscapaComodinesYQuitaEspacios(string text, string expected)
    {
        Assert.Equal(expected, LikePatterns.Contains(text));
    }
}
