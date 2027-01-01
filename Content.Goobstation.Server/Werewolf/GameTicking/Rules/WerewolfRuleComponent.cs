// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.Audio;

namespace Content.Goobstation.Server.Werewolf.GameTicking.Rules;

[RegisterComponent, Access(typeof(WerewolfRuleSystem))]
public sealed partial class WerewolfRuleComponent : Component
{
    [DataField]
    public SoundSpecifier BriefingSound = new SoundPathSpecifier("/Audio/_DV/Voice/Vulpkanin/howl.ogg");
}
