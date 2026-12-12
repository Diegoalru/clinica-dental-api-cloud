using System.Reflection;
using clinica_dental_api_cloud.Controllers;
using clinica_dental_api_cloud.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace clinica_dental_api_cloud.Tests;

/// <summary>
/// Quién puede llamar a cada endpoint. La tabla es la de la sección 7 de la guía del proyecto: un endpoint nuevo, o
/// uno que cambia de acceso, se registra aquí a propósito. Si alguien olvida el [Authorize] de una acción, falla.
/// </summary>
public class EndpointAccessTests
{
    private const string Public = "público";
    private const string Authenticated = "con sesión";

    // "VERBO /ruta" (sin el prefijo /api/v1) → acceso: público, con sesión o los roles en orden alfabético
    private static readonly Dictionary<string, string> Expected = new()
    {
        ["GET /health"] = Public,

        ["POST /auth/login"] = Public,
        ["POST /auth/register"] = Public,
        ["POST /auth/activate-patient"] = Public,
        ["POST /auth/staff"] = OnlyRoles(Roles.Admin),
        ["GET /auth/me"] = Authenticated,

        ["GET /services"] = Authenticated,
        ["GET /services/all"] = OnlyRoles(Roles.Admin),
        ["POST /services"] = OnlyRoles(Roles.Admin),
        ["PUT /services/{id:long}"] = OnlyRoles(Roles.Admin),

        ["GET /specialties"] = OnlyRoles(Roles.Admin),
        ["POST /specialties"] = OnlyRoles(Roles.Admin),

        ["GET /dentists"] = Authenticated,
        ["GET /dentists/me"] = OnlyRoles(Roles.Dentist),
        ["GET /dentists/me/patients"] = OnlyRoles(Roles.Dentist),
        ["GET /dentists/all"] = OnlyRoles(Roles.Admin),
        ["GET /dentists/{id:long}"] = OnlyRoles(Roles.Admin),
        ["PUT /dentists/{id:long}"] = OnlyRoles(Roles.Admin),
        ["PATCH /dentists/{id:long}/status"] = OnlyRoles(Roles.Admin),
        ["PUT /dentists/{id:long}/services"] = OnlyRoles(Roles.Admin),
        ["PUT /dentists/{id:long}/schedules"] = OnlyRoles(Roles.Admin),
        ["POST /dentists/{id:long}/blocks"] = OnlyRoles(Roles.Admin),
        ["DELETE /dentists/{id:long}/blocks/{blockId:long}"] = OnlyRoles(Roles.Admin),

        ["GET /patients"] = OnlyRoles(Roles.Admin, Roles.Receptionist),
        ["GET /patients/me"] = OnlyRoles(Roles.Patient),
        ["GET /patients/{id:long}"] = OnlyRoles(Roles.Admin, Roles.Receptionist),
        ["POST /patients"] = OnlyRoles(Roles.Admin, Roles.Receptionist),
        ["PUT /patients/{id:long}"] = OnlyRoles(Roles.Admin, Roles.Receptionist),
        ["POST /patients/{id:long}/invitation"] = OnlyRoles(Roles.Admin, Roles.Receptionist),

        // Con sesión: AppointmentService filtra qué citas ve cada rol y qué estados puede poner
        ["GET /appointments"] = Authenticated,
        ["GET /appointments/{id:long}"] = Authenticated,
        ["PATCH /appointments/{id:long}/status"] = Authenticated,
        ["GET /appointments/availability"] = OnlyRoles(Roles.Admin, Roles.Receptionist, Roles.Patient),
        ["POST /appointments"] = OnlyRoles(Roles.Admin, Roles.Receptionist, Roles.Patient),
        ["PATCH /appointments/{id:long}/reschedule"] = OnlyRoles(Roles.Admin, Roles.Receptionist),
        ["POST /appointments/{id:long}/notifications/resend"] = OnlyRoles(Roles.Admin, Roles.Receptionist),

        // Datos clínicos: MedicalRecordService limita además a las citas y pacientes del odontólogo con sesión
        ["POST /appointments/{id:long}/medical-record"] = OnlyRoles(Roles.Dentist),
        ["GET /appointments/{id:long}/medical-record"] = OnlyRoles(Roles.Dentist),
        ["GET /patients/{id:long}/medical-records"] = OnlyRoles(Roles.Dentist),

        ["GET /reports/appointments"] = OnlyRoles(Roles.Admin),
        ["GET /reports/filters"] = OnlyRoles(Roles.Admin),

        ["GET /users"] = OnlyRoles(Roles.Admin),
        ["PUT /users/{id:long}"] = OnlyRoles(Roles.Admin),
        ["PATCH /users/{id:long}/status"] = OnlyRoles(Roles.Admin),
    };

    private static readonly Dictionary<string, string> Actual = ReadControllers();

    public static TheoryData<string> Endpoints => [.. Expected.Keys];

    [Theory]
    [MemberData(nameof(Endpoints))]
    public void Endpoint_TieneElAccesoDeLaTabla(string endpoint)
    {
        Assert.True(Actual.TryGetValue(endpoint, out var access), $"{endpoint} está en la tabla, pero no en el API.");
        Assert.Equal(Expected[endpoint], access);
    }

    [Fact]
    public void TodosLosEndpoints_EstanEnLaTabla()
    {
        var missing = Actual.Where(e => !Expected.ContainsKey(e.Key)).Select(e => $"{e.Key} ({e.Value})").ToList();

        Assert.True(missing.Count == 0,
            $"Agregue a la tabla de esta prueba, y a la de la guía: {string.Join(", ", missing)}.");
    }

    private static Dictionary<string, string> ReadControllers()
    {
        var controllers = typeof(UsersController).Assembly.GetTypes()
            .Where(type => type is { IsAbstract: false, IsPublic: true } && type.IsAssignableTo(typeof(ControllerBase)));

        var endpoints = new Dictionary<string, string>();
        foreach (var controller in controllers)
        {
            var prefix = controller.GetCustomAttribute<RouteAttribute>()?.Template;
            var actions = controller
                .GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(method => !method.IsSpecialName && method.GetCustomAttribute<NonActionAttribute>() is null);

            foreach (var action in actions)
                foreach (var (verb, template) in RoutesOf(action))
                    // Add y no el indexador: dos acciones con el mismo verbo y ruta son un error
                    endpoints.Add($"{verb} /{string.Join('/', new[] { prefix, template }.Where(part => part is not null))}",
                        AccessOf(controller, action));
        }

        return endpoints;
    }

    // Un método público sin [HttpGet], [HttpPost]... también es una acción, y responde a cualquier verbo
    private static IEnumerable<(string Verb, string? Template)> RoutesOf(MethodInfo action)
    {
        var routes = action.GetCustomAttributes<HttpMethodAttribute>().ToList();
        return routes.Count == 0
            ? [("CUALQUIERA", action.Name)]
            : routes.SelectMany(route => route.HttpMethods.Select(verb => (verb, route.Template)));
    }

    // Igual que ASP.NET Core: [AllowAnonymous] gana, y los [Authorize] de la clase y de la acción se cumplen todos
    private static string AccessOf(Type controller, MethodInfo action)
    {
        object[] attributes = [.. controller.GetCustomAttributes(inherit: true), .. action.GetCustomAttributes(inherit: true)];
        var rules = attributes.OfType<IAuthorizeData>().ToList();

        if (attributes.OfType<IAllowAnonymous>().Any() || rules.Count == 0)
            return Public;

        var roleSets = rules
            .Where(rule => rule.Roles is not null)
            .Select(rule => rule.Roles!.Split(',', StringSplitOptions.TrimEntries))
            .ToList();

        return roleSets.Count == 0
            ? Authenticated
            : OnlyRoles([.. roleSets.Aggregate((allowed, next) => [.. allowed.Intersect(next)])]);
    }

    private static string OnlyRoles(params string[] roles) => string.Join(", ", roles.Order(StringComparer.Ordinal));
}
