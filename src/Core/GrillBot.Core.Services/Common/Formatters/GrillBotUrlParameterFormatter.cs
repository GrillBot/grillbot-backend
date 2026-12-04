using Refit;
using System.Reflection;

namespace GrillBot.Core.Services.Common.Formatters;

internal class GrillBotUrlParameterFormatter : DefaultUrlParameterFormatter
{
    public override string? Format(object? value, IParameterAttributeProvider attributeProvider, Type type)
    {
        if (value is null)
            return null;

        var parameterType = value.GetType();
        if (parameterType.IsEnum && parameterType.GetCustomAttribute<FlagsAttribute>() is not null)
            return ((int)value).ToString();

        return base.Format(value, attributeProvider, type);
    }
}
