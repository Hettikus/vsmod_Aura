using System.Reflection;
using System.Reflection.Emit;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

// IPlayer has an internal abstract overload on 1.22.8. DispatchProxy cannot override
// it. Supply the interface via implicit method matching, implementing just Entity.
// The two versions have different signatures, so use the current interface contract.
internal static class SimulatedPlayer
{
    private static readonly System.Func<EntityPlayer,IServerPlayer> factory =
        FixedReply.Factory<IServerPlayer,EntityPlayer>("get_Entity");
    internal static IServerPlayer Create(EntityPlayer player) => factory(player);
}

// DispatchProxy also allocates an object array and boxes the layer number for
// every voxel in a sight ray. A constant getter keeps that out of the samples.
internal static class FixedReply
{
    internal static System.Func<TValue,TApi> Factory<TApi,TValue>(string getter)
        where TApi:class where TValue:class
    {
        var api=typeof(TApi);
        var assembly=AssemblyBuilder.DefineDynamicAssembly(new("Aura.Test."+api.Name),AssemblyBuilderAccess.Run);
        var type=assembly.DefineDynamicModule("Test").DefineType("Simulated"+api.Name,TypeAttributes.Public);
        type.AddInterfaceImplementation(api);
        var field=type.DefineField("Value",typeof(TValue),FieldAttributes.Public);
        foreach(var contract in new[]{api}.Concat(api.GetInterfaces()))
        foreach(var m in contract.GetMethods(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly))
        {
            if(!m.IsAbstract) continue;
            var method=type.DefineMethod(m.Name,MethodAttributes.Public|MethodAttributes.Virtual|MethodAttributes.NewSlot);
            var parameters=m.IsGenericMethod ? method.DefineGenericParameters(m.GetGenericArguments().Select(t=>t.Name).ToArray()) : [];
            // IBlockAccessor has generic GetBlockEntity<T> overloads constrained to BlockEntity.
            foreach(var arg in m.GetGenericArguments())
            {
                var parameter=parameters[arg.GenericParameterPosition];
                parameter.SetGenericParameterAttributes(arg.GenericParameterAttributes);
                foreach(var constraint in arg.GetGenericParameterConstraints())
                    if(constraint.IsInterface) parameter.SetInterfaceConstraints(constraint);
                    else parameter.SetBaseTypeConstraint(constraint);
            }
            Type Resolve(Type t)=>t.IsGenericParameter?parameters[t.GenericParameterPosition]:t;
            method.SetReturnType(Resolve(m.ReturnType));
            method.SetParameters(m.GetParameters().Select(p=>Resolve(p.ParameterType)).ToArray());
            var il=method.GetILGenerator();
            if(m.Name==getter && m.ReturnType.IsAssignableFrom(typeof(TValue)))
            {
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld,field);
                il.Emit(OpCodes.Ret);
            }
            else il.ThrowException(typeof(NotSupportedException));
        }
        var implementation=type.CreateType()!;
        var value=implementation.GetField("Value")!;
        return reply=>
        {
            var result=(TApi)Activator.CreateInstance(implementation)!;
            value.SetValue(result,reply);
            return result;
        };
    }
}
