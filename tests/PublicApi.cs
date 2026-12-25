using System.Globalization;
using System.Reflection;
using System.Runtime.CompilerServices;
using Aura;

// Inspect Aura's exported signatures only. Do not include inherited game members.
internal static class PublicApi
{
    internal static string Describe()
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var nulls = new NullabilityInfoContext();
        string Name(Type type, NullabilityInfo? info = null)
        {
            string suffix = info?.ReadState == NullabilityState.Nullable && !type.IsValueType ? "?" : "";
            if (type.IsArray) return Name(type.GetElementType()!, info?.ElementType) + "[]" + suffix;
            if (type.IsByRef) return Name(type.GetElementType()!, info) + "&";
            if (Nullable.GetUnderlyingType(type) is {} underlying) return Name(underlying) + "?";
            string name = (type.FullName ?? type.Name).Split('`')[0];
            if (type.IsGenericType)
                name += "<"+string.Join(", ",type.GenericTypeArguments.Select((t,i) => Name(t,info?.GenericTypeArguments[i])))+">";
            return name + suffix;
        }
        string Parameter(ParameterInfo p) =>
            (p.IsDefined(typeof(ParamArrayAttribute)) ? "params " : p.IsOut ? "out " : "") +
            Name(p.ParameterType, nulls.Create(p)) + " " + p.Name +
            (p.HasDefaultValue ? " = " + (p.DefaultValue == null ? "null" :
                p.DefaultValue is string s ? "\"" + s + "\"" : Convert.ToString(p.DefaultValue,CultureInfo.InvariantCulture)) : "");
        IEnumerable<string> Members(Type type)
        {
            foreach (var f in type.GetFields(flags).Where(f => !f.IsSpecialName))
                yield return Name(f.FieldType) + " " + f.Name + (f.IsLiteral ? " = " + f.GetRawConstantValue() : "");
            foreach (var e in type.GetEvents(flags))
                yield return "event " + Name(e.EventHandlerType!,nulls.Create(e)) + " " + e.Name;
            foreach (var p in type.GetProperties(flags))
            {
                string write = p.SetMethod is not {IsPublic:true} setter ? "" :
                    setter.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(IsExternalInit)) ? " init" : " set";
                yield return (p.IsDefined(typeof(RequiredMemberAttribute)) ? "required " : "") +
                    (p.GetMethod?.IsStatic == true ? "static " : "") + Name(p.PropertyType,nulls.Create(p)) +
                    " " + p.Name + " { get" + write + " }";
            }
            foreach (var ctor in type.GetConstructors(flags))
                yield return type.Name+"("+string.Join(", ",ctor.GetParameters().Select(Parameter))+")";
            foreach (var method in type.GetMethods(flags))
            {
                if (method.IsSpecialName && !method.Name.StartsWith("op_",StringComparison.Ordinal)) continue;
                if (method.IsDefined(typeof(CompilerGeneratedAttribute))) continue;
                var args = method.GetGenericArguments();
                string generic = args.Length == 0 ? "" : "<"+string.Join(", ",args.Select(a=>a.Name))+">";
                string constraints = string.Concat(args.Select(a => $" where {a.Name} : {a.GenericParameterAttributes} " +
                    string.Join(", ",a.GetGenericParameterConstraints().Select(t=>Name(t)))));
                yield return (method.IsStatic ? "static " : method.IsAbstract ? "abstract " : "") +
                    Name(method.ReturnType,nulls.Create(method.ReturnParameter))+" "+method.Name+generic+
                    "("+string.Join(", ",method.GetParameters().Select(Parameter))+")"+constraints;
            }
        }
        var lines = new List<string>();
        foreach (var type in typeof(AuraSystem).Assembly.GetExportedTypes().OrderBy(t => t.FullName,StringComparer.Ordinal))
        {
            var bases = type.GetInterfaces().Where(t => t.Assembly == type.Assembly).Select(t=>Name(t)).Order(StringComparer.Ordinal);
            var kind = type.IsInterface ? "interface" : type.IsEnum ? "enum" : type.IsValueType ? "struct" : type.IsSealed ? "sealed class" : "class";
            var parents = string.Join(", ",type.BaseType == null ? bases : bases.Prepend(Name(type.BaseType)));
            lines.Add(kind+" "+Name(type)+(parents.Length == 0 ? "" : " : "+parents));
            lines.AddRange(Members(type).Order(StringComparer.Ordinal).Select(m => "    "+m));
        }
        return string.Join("\n",lines)+"\n";
    }
}
