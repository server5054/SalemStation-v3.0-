## Roles

roles-antag-werewolf-name = Werewolf
roles-antag-werewolf-description = Prowl the station as a savage creature of the night. Feed, and spread the curse to form a pack.
roles-antag-werewolf-converted-name = Converted Werewolf
roles-antag-werewolf-converted-description = You have been cursed with lycanthropy. Run with the pack that made you.

role-subtype-werewolf = Werewolf
role-subtype-werewolf-converted = Converted Werewolf

werewolf-roundend-name = werewolf
werewolf-roundend-pack = The werewolves cursed [color=red]{$count}[/color] {$count ->
    [one] crew member
    *[other] crew members
} into their packs.

werewolf-role-greeting =
    You are a werewolf, a savage creature of the night. And in space, it is always night somewhere...
    Use your humanoid form to blend in and track prey by scent. Unleash the beast at the cost of your hunger.
    In your werewolf form you are far tougher, your claws can tear through a crowd, and you can bestow the curse on {$curses} people.
    You cannot die unless you are bound in silver - but beware holy weapons, silver and wolfsbane.
werewolf-role-briefing = You are a werewolf. Keep your stomach full, curse others into your pack, take control of the station as its alpha and survive. Only silver restraints can let you die; holy damage hurts you more.
werewolf-converted-briefing = You have been cursed with lycanthropy! Soon the beast will burst out of you, and it will return at random. You are now part of the werewolf's pack. Wolfsbane can cure you while you live.

objective-issuer-werewolf = [color=#8a8a8a]The Hunger[/color]
objective-condition-werewolf-pack-title = Form a pack of {$count}.
objective-condition-werewolf-pack-description = Bestow the curse of lycanthropy on {$count} people.

## Transformation

werewolf-transform-start = {CAPITALIZE(THE($user))} begins to convulse as fur sprouts from {POSS-ADJ($user)} skin!
werewolf-transform-hungry = You are too hungry to unleash the beast.
werewolf-transform-cuffed = The restraints hold the beast back!
werewolf-transform-popup = {CAPITALIZE(THE($parent))} transforms into a snarling werewolf!
werewolf-revert-start = {CAPITALIZE(THE($user))} begins to shrink as the fur recedes.
werewolf-revert-locked = The beast won't let you go yet!
werewolf-revert-popup = The werewolf shrinks back into {THE($child)}.
werewolf-random-revert = The curse loosens its grip on you.
werewolf-gun-blocked = Your claws are too clumsy to use a gun!

## Abilities

werewolf-pounce = {CAPITALIZE(THE($user))} pounces!
werewolf-toss = {CAPITALIZE(THE($user))} hurls {THE($target)} away!
werewolf-toss-fail = You can't get a grip on {THE($target)}.
werewolf-thrash = {CAPITALIZE(THE($user))} thrashes around wildly!
werewolf-howl = {CAPITALIZE(THE($user))} lets out a bone-chilling howl!
werewolf-curse-start = {CAPITALIZE(THE($user))} sinks {POSS-ADJ($user)} fangs into {THE($target)}!
werewolf-curse-success = The curse takes hold of {THE($target)}. They will join your pack.
werewolf-curse-none-left = You cannot bestow the curse on anyone else.
werewolf-curse-invalid = {CAPITALIZE(THE($target))} can't carry the curse.
werewolf-curse-already = {CAPITALIZE(THE($target))} already carries the curse.

## Wolfsbane

seeds-wolfsbane-name = wolfsbane
seeds-wolfsbane-display-name = wolfsbane plant

wolfsbane-start = {CAPITALIZE(THE($user))} presses wolfsbane against {THE($target)}!
wolfsbane-no-effect = The wolfsbane has no effect on {THE($target)}. This curse runs too deep.
wolfsbane-dead = The wolfsbane can only draw the curse out of the living.
wolfsbane-cured = The curse has been drawn out.
werewolf-cured = The curse leaves your body. You feel human again.

## Admin

admin-verb-text-make-werewolf = Make Werewolf
admin-verb-make-werewolf = Make the target into a werewolf.

## Research

research-technology-blessed-munitions = Blessed Munitions
