using FluentAssertions;
using GoldmoneyBackend.Application.Common.Interfaces;

namespace GoldmoneyBackend.Application.Tests.Auth;

public sealed class RolesUsuarioTests
{
    [Theory]
    [InlineData("Admin", new[] { "Admin", "Manager", "Analyst" })]
    [InlineData("manager ", new[] { "Manager", "Analyst" })]
    [InlineData("Analyst", new[] { "Analyst" })]
    [InlineData("Cajero", new[] { "Cajero" })]
    public void Expandir_IncluyeLosRolesDeMenosPrivilegios(string codigo, string[] esperado)
    {
        RolesUsuario.Expandir(codigo).Should().Equal(esperado);
    }
}
