using System.Numerics;
using Vintagestory.API.Client;
using Newtonsoft.Json.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;

namespace Aura;

internal sealed class BlockModel(Shape? shape, CompositeShape? model, JObject? mappings, Action<string> warning)
{
    private readonly Dictionary<string,ToolAnchor?> anchors = new(StringComparer.Ordinal);
    internal Shape? Shape => shape;
    internal Matrix4x4 Rotation { get; } = Transform(model);

    internal static Matrix4x4 Transform(CompositeShape? model)
    {
        if (model == null) return Matrix4x4.Identity;
        var matrix = new Matrixf().Translate(.5f,.5f,.5f)
            .Rotate(model.rotateX*GameMath.DEG2RAD, model.rotateY*GameMath.DEG2RAD, model.rotateZ*GameMath.DEG2RAD)
            .Translate(-.5f,-.5f,-.5f);
        return ToolAnchor.Matrix(matrix.Values);
    }

    internal ToolAnchor? Find(string name)
    {
        if (anchors.TryGetValue(name,out var cached)) return cached;
        try
        {
            if (shape == null) throw new ArgumentException("Missing block shape");
            var map = mappings?[name] as JObject ?? new JObject { ["element"]=name };
            return anchors[name]=ToolAnchor.Build(shape,map);
        }
        catch (Exception ex)
        {
            warning($"Skipping anchor {name}: {ex.Message}");
            return anchors[name]=null;
        }
    }
}
