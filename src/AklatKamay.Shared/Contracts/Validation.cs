using System.ComponentModel.DataAnnotations;

namespace AklatKamay.Shared.Contracts;

public static class Validation
{
    /// <summary>Returns the first validation error, or null when the object is valid.</summary>
    public static string? FirstError(object instance)
    {
        var results = new List<ValidationResult>();
        return Validator.TryValidateObject(instance, new ValidationContext(instance), results, validateAllProperties: true)
            ? null
            : results[0].ErrorMessage;
    }
}
