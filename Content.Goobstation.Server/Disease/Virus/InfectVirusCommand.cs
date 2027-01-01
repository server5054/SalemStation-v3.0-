// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Shared.Disease.Virus;
using Content.Server.Administration;
using Content.Shared.Administration;
using Robust.Shared.Console;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server.Disease.Virus;

/// <summary>
/// infectvirus &lt;entity&gt; &lt;simple disease id | symptom ids...&gt;
/// </summary>
[AdminCommand(AdminFlags.Fun)]
public sealed partial class InfectVirusCommand : LocalizedEntityCommands
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private VirusSystem _virus = default!;

    public override string Command => "infectvirus";

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length < 2)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            return;
        }

        if (!NetEntity.TryParse(args[0], out var netEntity) || !EntityManager.TryGetEntity(netEntity, out var target))
        {
            shell.WriteError(Loc.GetString("shell-invalid-entity-id"));
            return;
        }

        VirusStrain strain;
        if (args.Length == 2 && _proto.TryIndex<EntityPrototype>(args[1], out var preset) && preset.TryGetComponent<VirusComponent>(out _, EntityManager.ComponentFactory))
        {
            strain = new VirusStrain { Preset = args[1] };
        }
        else
        {
            strain = new VirusStrain();
            foreach (var id in args.Skip(1))
            {
                if (!_proto.TryIndex<VirusSymptomPrototype>(id, out var symptom))
                {
                    shell.WriteError(Loc.GetString("cmd-infectvirus-unknown", ("id", id)));
                    return;
                }

                if (!strain.HasSymptom(symptom.ID) && strain.Symptoms.Count < SharedVirusSystem.SymptomLimit)
                    strain.Symptoms.Add(new VirusSymptomEntry(symptom.ID, symptom.NeuterOnAdd));
            }
        }

        if (!_virus.TryInfect(target.Value, strain, true))
        {
            shell.WriteError(Loc.GetString("cmd-infectvirus-failed"));
            return;
        }

        shell.WriteLine(Loc.GetString("cmd-infectvirus-success", ("name", _virus.GetVirusName(strain))));
    }

    public override CompletionResult GetCompletion(IConsoleShell shell, string[] args)
    {
        if (args.Length == 1)
            return CompletionResult.FromHint(Loc.GetString("cmd-infectvirus-arg-entity"));

        var options = _proto.EnumeratePrototypes<VirusSymptomPrototype>().Select(p => p.ID);
        if (args.Length == 2)
        {
            options = options.Concat(_proto.EnumeratePrototypes<EntityPrototype>()
                .Where(p => !p.Abstract && p.TryGetComponent<VirusComponent>(out _, EntityManager.ComponentFactory) && p.ID != VirusSystem.AdvancedVirusPrototype)
                .Select(p => p.ID));
        }

        return CompletionResult.FromHintOptions(options.OrderBy(o => o), Loc.GetString("cmd-infectvirus-arg-virus"));
    }
}
