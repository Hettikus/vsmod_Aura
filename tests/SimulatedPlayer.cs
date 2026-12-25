using System.Reflection;
using System.Reflection.Emit;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

// IPlayer has an internal abstract overload on 1.22.8. DispatchProxy cannot override
// it. Supply the interface via implicit method matching, implementing just Entity.
// The two versions have different signatures, so use the current interface contract.
internal static class SimulatedPlayer
{
    private static readonly Type PlayerType=Build();
    internal static IServerPlayer Create(EntityPlayer player)
    {
        var result=(IServerPlayer)Activator.CreateInstance(PlayerType)!;
        PlayerType.GetField("Recipient")!.SetValue(result,player);
        return result;
    }

    private static Type Build()
    {
        var assembly=AssemblyBuilder.DefineDynamicAssembly(new("Aura.TestPlayers"),AssemblyBuilderAccess.Run);
        var type=assembly.DefineDynamicModule("Test").DefineType("SimulatedRecipient",TypeAttributes.Public);
        type.AddInterfaceImplementation(typeof(IServerPlayer));
        var field=type.DefineField("Recipient",typeof(EntityPlayer),FieldAttributes.Public);
        foreach(var contract in new[]{typeof(IServerPlayer)}.Concat(typeof(IServerPlayer).GetInterfaces()))
        foreach(var m in contract.GetMethods(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.DeclaredOnly))
        {
            if(!m.IsAbstract) continue;
            var method=type.DefineMethod(m.Name,MethodAttributes.Public|MethodAttributes.Virtual|MethodAttributes.NewSlot);
            var parameters=m.IsGenericMethod ? method.DefineGenericParameters(m.GetGenericArguments().Select(t=>t.Name).ToArray()) : [];
            Type Resolve(Type t)=>t.IsGenericParameter?parameters[t.GenericParameterPosition]:t;
            method.SetReturnType(Resolve(m.ReturnType));
            method.SetParameters(m.GetParameters().Select(p=>Resolve(p.ParameterType)).ToArray());
            var il=method.GetILGenerator();
            if(m.Name=="get_Entity")
            {
                il.Emit(OpCodes.Ldarg_0);
                il.Emit(OpCodes.Ldfld,field);
                il.Emit(OpCodes.Ret);
            }
            else il.ThrowException(typeof(NotSupportedException));
        }
        return type.CreateType()!;
    }
}
