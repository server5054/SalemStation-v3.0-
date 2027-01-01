// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Text;
using Content.Goobstation.Shared.Werewolf.Components;
using Content.Goobstation.Shared.Werewolf.Roles;
using Content.Server.Antag;
using Content.Server.GameTicking.Rules;
using Content.Server.Objectives;
using Content.Server.Roles;

namespace Content.Goobstation.Server.Werewolf.GameTicking.Rules;

public sealed partial class WerewolfRuleSystem : GameRuleSystem<WerewolfRuleComponent>
{
    [Dependency] private AntagSelectionSystem _antag = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<WerewolfRuleComponent, AfterAntagEntitySelectedEvent>(OnSelectAntag);
        SubscribeLocalEvent<WerewolfRuleComponent, ObjectivesTextPrependEvent>(OnTextPrepend);
        SubscribeLocalEvent<WerewolfRoleComponent, GetBriefingEvent>(OnGetBriefing);
        SubscribeLocalEvent<WerewolfConvertedRoleComponent, GetBriefingEvent>(OnGetConvertedBriefing);
    }

    private void OnSelectAntag(Entity<WerewolfRuleComponent> ent, ref AfterAntagEntitySelectedEvent args)
    {
        MakeWerewolf(args.EntityUid, ent.Comp);
    }

    /// <summary>
    /// Makes someone an original werewolf. The mind role and objectives are handled by antag selection.
    /// </summary>
    public void MakeWerewolf(EntityUid target, WerewolfRuleComponent rule)
    {
        var comp = EnsureComp<WerewolfComponent>(target);
        _antag.SendBriefing(target,
            Loc.GetString("werewolf-role-greeting", ("curses", comp.CursesRemaining)),
            Color.DarkRed,
            rule.BriefingSound);
    }

    private void OnGetBriefing(Entity<WerewolfRoleComponent> ent, ref GetBriefingEvent args)
    {
        args.Append(Loc.GetString("werewolf-role-briefing"));
    }

    private void OnGetConvertedBriefing(Entity<WerewolfConvertedRoleComponent> ent, ref GetBriefingEvent args)
    {
        args.Append(Loc.GetString("werewolf-converted-briefing"));
    }

    private void OnTextPrepend(Entity<WerewolfRuleComponent> ent, ref ObjectivesTextPrependEvent args)
    {
        var pack = 0;
        var query = EntityQueryEnumerator<WerewolfRoleComponent>();
        while (query.MoveNext(out _, out var role))
        {
            pack += role.PackSize;
        }

        var sb = new StringBuilder(args.Text);
        sb.AppendLine(Loc.GetString("werewolf-roundend-pack", ("count", pack)));
        args.Text = sb.ToString();
    }
}
