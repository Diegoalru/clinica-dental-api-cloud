using System.ComponentModel.DataAnnotations;
using clinica_dental_api_cloud.DTOs.MedicalRecords;

namespace clinica_dental_api_cloud.Tests;

/// <summary>
/// Validación de POST /appointments/{id}/medical-record: lo que [ApiController] convierte en 400 antes de llegar al
/// servicio.
/// </summary>
public class MedicalRecordRequestValidationTests
{
    private static List<ValidationResult> Validate(object request)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(request, new ValidationContext(request), results, validateAllProperties: true);
        return results;
    }

    private static SaveMedicalRecordRequest ValidRecord() => new()
    {
        Symptoms = "Sensibilidad al frío",
        PhysicalExam = "Caries oclusal en pieza 46",
        Diagnosis = "Caries dental",
        TreatmentPlan = "Restauración con resina",
        Prescriptions = "Ibuprofeno 400 mg",
        ClinicalNotes = "Control en 3 meses"
    };

    private static void Set(SaveMedicalRecordRequest request, string field, string? value) =>
        typeof(SaveMedicalRecordRequest).GetProperty(field)!.SetValue(request, value);

    [Fact]
    public void Expediente_Completo_EsValido()
    {
        Assert.Empty(Validate(ValidRecord()));
    }

    [Fact]
    public void Expediente_SoloConLosObligatorios_EsValido()
    {
        var request = ValidRecord();
        request.Symptoms = null;
        request.Prescriptions = null;
        request.ClinicalNotes = null;

        Assert.Empty(Validate(request));
    }

    [Theory]
    [InlineData(nameof(SaveMedicalRecordRequest.PhysicalExam), null, "El examen físico es obligatorio.")]
    [InlineData(nameof(SaveMedicalRecordRequest.PhysicalExam), "   ", "El examen físico es obligatorio.")]
    [InlineData(nameof(SaveMedicalRecordRequest.Diagnosis), "", "El diagnóstico es obligatorio.")]
    [InlineData(nameof(SaveMedicalRecordRequest.Diagnosis), " \n ", "El diagnóstico es obligatorio.")]
    [InlineData(nameof(SaveMedicalRecordRequest.TreatmentPlan), null, "El plan de tratamiento es obligatorio.")]
    [InlineData(nameof(SaveMedicalRecordRequest.TreatmentPlan), "   ", "El plan de tratamiento es obligatorio.")]
    public void CampoObligatorio_VacioOEnBlanco_DaError(string field, string? value, string message)
    {
        var request = ValidRecord();
        Set(request, field, value);

        var error = Assert.Single(Validate(request));
        Assert.Equal(message, error.ErrorMessage);
        Assert.Equal([field], error.MemberNames);
    }

    [Fact]
    public void Expediente_Vacio_DaUnErrorPorCadaObligatorio()
    {
        var fields = Validate(new SaveMedicalRecordRequest()).SelectMany(error => error.MemberNames).Order();

        Assert.Equal(
        [
            nameof(SaveMedicalRecordRequest.Diagnosis),
            nameof(SaveMedicalRecordRequest.PhysicalExam),
            nameof(SaveMedicalRecordRequest.TreatmentPlan)
        ], fields);
    }

    [Theory]
    [InlineData(nameof(SaveMedicalRecordRequest.Symptoms), 2000)]
    [InlineData(nameof(SaveMedicalRecordRequest.PhysicalExam), 4000)]
    [InlineData(nameof(SaveMedicalRecordRequest.Diagnosis), 2000)]
    [InlineData(nameof(SaveMedicalRecordRequest.TreatmentPlan), 4000)]
    [InlineData(nameof(SaveMedicalRecordRequest.Prescriptions), 2000)]
    [InlineData(nameof(SaveMedicalRecordRequest.ClinicalNotes), 4000)]
    public void Textos_RespetanElLargoMaximo(string field, int max)
    {
        var request = ValidRecord();

        Set(request, field, new string('a', max));
        Assert.Empty(Validate(request));

        Set(request, field, new string('a', max + 1));
        Assert.Equal([field], Assert.Single(Validate(request)).MemberNames);
    }
}
