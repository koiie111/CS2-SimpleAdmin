using CounterStrikeSharp.API;
using System.Globalization;
using CounterStrikeSharp.API.Modules.Cvars;

namespace CS2_SimpleAdmin_FunCommands;

// Take the complete snapshot before the first write. Restore only values still owned by this round.
internal sealed class RoundSettings
{
    private sealed record Change(ConVar Variable, string Original, string Applied);
    private readonly List<Change> _changes = [];

    internal void Apply(IReadOnlyDictionary<string, string> settings)
    {
        var pending = new List<Change>(settings.Count);
        foreach (var (name, value) in settings)
        {
            var variable = ConVar.Find(name) ?? throw new InvalidOperationException($"Missing ConVar: {name}");
            var original = Read(variable);
            var expected = variable.Type switch
            {
                ConVarType.Bool => value == "1" ? "1" : "0",
                ConVarType.Float32 => float.Parse(value, CultureInfo.InvariantCulture).ToString("R", CultureInfo.InvariantCulture),
                _ => value
            };
            if (original != expected) pending.Add(new(variable, original, expected));
        }
        foreach (var change in pending)
        {
            _changes.Add(change);
            Write(change.Variable, change.Applied);
            var actual = Read(change.Variable);
            if (actual != change.Applied)
            {
                // A server-side clamp is also our write. Include it in the rollback.
                _changes[^1] = change with { Applied = actual };
                throw new InvalidOperationException($"CS2 did not accept {change.Variable.Name}");
            }
        }
    }

    internal void Restore(Action<Exception> onError)
    {
        for (var i = _changes.Count - 1; i >= 0; i--)
        {
            var change = _changes[i];
            try
            {
                if (Read(change.Variable) == change.Applied) Write(change.Variable, change.Original);
            }
            catch (Exception ex) { onError(ex); }
        }
        _changes.Clear();
    }

    private static string Read(ConVar variable) => variable.Type switch
    {
        ConVarType.Bool => variable.GetPrimitiveValue<bool>() ? "1" : "0",
        ConVarType.Int32 => variable.GetPrimitiveValue<int>().ToString(CultureInfo.InvariantCulture),
        ConVarType.Float32 => variable.GetPrimitiveValue<float>().ToString("R", CultureInfo.InvariantCulture),
        ConVarType.String => variable.StringValue,
        _ => throw new InvalidOperationException($"Unsupported type for {variable.Name}: {variable.Type}")
    };

    private static void Write(ConVar variable, string value)
    {
        switch (variable.Type)
        {
            case ConVarType.Bool: variable.SetValue(value == "1"); break;
            case ConVarType.Int32: variable.SetValue(int.Parse(value, CultureInfo.InvariantCulture)); break;
            case ConVarType.Float32: variable.SetValue(float.Parse(value, CultureInfo.InvariantCulture)); break;
            case ConVarType.String: variable.StringValue = value; break;
            default: throw new InvalidOperationException($"Unsupported type for {variable.Name}: {variable.Type}");
        }
    }
}
