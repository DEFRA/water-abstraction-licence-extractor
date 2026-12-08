using System.Globalization;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace WALE.Api.ModelBinding;

// NSwag types a DateOnly parameter as a JavaScript Date and sends toISOString(), so the portal
// sends "2026-12-03T00:00:00.000Z" where the default binder takes only the date and answers 400.
public class DateOnlyModelBinder : IModelBinder
{
    public Task BindModelAsync(ModelBindingContext bindingContext)
    {
        var value = bindingContext.ValueProvider
            .GetValue(bindingContext.ModelName)
            .FirstValue;

        if (string.IsNullOrWhiteSpace(value))
        {
            return Task.CompletedTask;
        }

        if (DateOnly.TryParse(value, CultureInfo.InvariantCulture, out var date)
            || (DateTime.TryParse(
                    value,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
                    out var timestamp)
                && (date = DateOnly.FromDateTime(timestamp)) != default))
        {
            bindingContext.Result = ModelBindingResult.Success(date);

            return Task.CompletedTask;
        }

        bindingContext.ModelState.TryAddModelError(
            bindingContext.ModelName,
            $"The value '{value}' is not a date.");

        return Task.CompletedTask;
    }
}

public class DateOnlyModelBinderProvider : IModelBinderProvider
{
    public IModelBinder? GetBinder(ModelBinderProviderContext context) =>
        Nullable.GetUnderlyingType(context.Metadata.ModelType) == typeof(DateOnly)
        || context.Metadata.ModelType == typeof(DateOnly)
            ? new DateOnlyModelBinder()
            : null;
}
