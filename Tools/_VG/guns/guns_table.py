"""Which of vg13's guns gen_vg_guns.py ports, and what the DM can't say about them.

BALLISTIC rows: (vg13 path under /obj/item/weapon/gun, entity id, options). Options:
    icon        vg13 update_icon() as VgFirearm fields: state (default: the type's icon_state), magStates, noMag,
                empty, emptyMag, ammoStep
    sprite      the state the item starts with, when it isn't the type's icon_state
    held        in-hand state, when it isn't item_state or the icon state
    pump        pump or bolt action: the sound of working it
    silencer    the suffix a mounted silencer adds to the icon state (SILENCECOMP guns whose update_icon() has one)
    silencerHeld  the in-hand state changes with a silencer on (NT22)
    scope       the state laid over the gun with a telescopic sight on (SCOPED guns)
    basic       fires this projectile with no ammo to load (path under /obj/item/projectile)
    unloaded    spawns empty
    name, desc  override
    components  more components

Left for later batches: the portal gun, gravity well gun, hookshot and whips, bows, the constructable guns (blast
cannon, railgun, flamethrower, revialver, laser musket), the lawgiver, the clown
launchers, the bee guns, and the lockbox, cyborg and admin variants.
"""

# vg13's gun parts (guns/gun_parts.dm): (path under /obj/item/gun_part, entity id, VgGunPart fields). The glock's
# full-auto kit isn't here: every gun fires one shot a click.
PARTS = [
    ('silencer', 'VgGunPartSilencer', {'kind': 'Silencer'}),
    ('silencer/loudencer', 'VgGunPartLoudencer', {'kind': 'Silencer'}),
    ('scope', 'VgGunPartScope', {'kind': 'Scope'}),
    ('universal_magwell_expansion_kit', 'VgGunPartMagwellKit', {'kind': 'MagwellKit'}),
]

BALLISTIC = [
    # Revolvers. The ones that keep their spent casings (CHAMBERSPENT) are SS14 revolvers.
    ('projectile/revolver', 'VgGunRevolver', {}),
    ('projectile/detective', 'VgGunDetective', {}),
    ('projectile/mateba', 'VgGunMateba', {}),
    ('projectile/colt', 'VgGunColt', {}),
    # update_icon(): "[initial(icon_state)][silenced ? "-silencer" : ""]"
    ('projectile/nagant', 'VgGunNagant', {'icon': {'state': 'nagant'}, 'silencer': '-silencer'}),
    # Pistols.
    ('projectile/pistol', 'VgGunStechkin', {'icon': {'empty': '-e'}, 'silencer': '-silencer'}),
    ('projectile/pistol/NT22', 'VgGunNT22', {'icon': {'empty': '-e'}, 'silencerHeld': True}),
    ('projectile/NTUSP', 'VgGunNTUSP', {'icon': {'state': 'secguncomp', 'empty': '-e'}, 'silencer': '-s'}),
    ('projectile/NTUSP/fancy', 'VgGunNTUSPFancy', {'sprite': 'secguncompfancy', 'icon': {'state': 'secguncompfancy', 'empty': '-e'},
                                                   'silencer': '-s'}),
    ('projectile/glock', 'VgGunGlock', {'icon': {'empty': '-e'}}),
    ('projectile/glock/fancy', 'VgGunGlockFancy', {'icon': {'empty': '-e'}}),
    ('projectile/luger', 'VgGunLuger', {'icon': {'noMag': 'empty'}}),
    ('projectile/beretta', 'VgGunBeretta', {'icon': {'empty': '-e'}}),
    ('projectile/automag', 'VgGunAutomag', {'icon': {'empty': '-e'}}),
    ('projectile/automag/prestige', 'VgGunAutomagPrestige', {'icon': {'empty': '-e'}}),
    ('projectile/deagle', 'VgGunDeagle', {}),
    ('projectile/deagle/gold', 'VgGunDeagleGold', {}),
    ('projectile/deagle/camo', 'VgGunDeagleCamo', {}),
    ('projectile/gyropistol', 'VgGunGyropistol', {'icon': {'magStates': {0: 'loaded'}}}),
    ('projectile/silenced', 'VgGunSilenced', {}),
    # Automatics.
    ('projectile/automatic', 'VgGunSaber', {'icon': {'magStates': {0: '-{max}'}, 'empty': '-e'}}),
    ('projectile/automatic/c20r', 'VgGunC20r', {'icon': {'magStates': {0: '-'}, 'ammoStep': 4}}),
    ('projectile/automatic/l6_saw', 'VgGunL6Saw',
     {'icon': {'state': 'l6closed', 'magStates': {0: ''}, 'ammoStep': 25, 'noMag': '-empty'},
      # attack_self() opens and closes the cover: "l6open..." states.
      'cover': 'l6open'}),
    ('projectile/automatic/microuzi', 'VgGunMicroUzi', {'icon': {'noMag': '-e'}}),
    ('projectile/automatic/uzi', 'VgGunUzi',
     {'icon': {'magStates': {16: '-S-', 24: '-ext-'}, 'ammoStep': 4, 'emptyMag': 'e', 'empty': '-e'}}),
    ('projectile/automatic/vector', 'VgGunVector', {'icon': {'magStates': {10: '-S', 20: '-L'}, 'empty': '-e'}}),
    ('projectile/automatic/xcom', 'VgGunAssaultRifle', {'icon': {'magStates': {0: '-{max}'}, 'empty': '-e'}}),
    # Shotguns.
    ('projectile/shotgun/pump', 'VgGunShotgun', {'pump': 'sound/weapons/shotgunpump.ogg'}),
    ('projectile/shotgun/pump/combat', 'VgGunCombatShotgun', {'pump': 'sound/weapons/shotgunpump.ogg'}),
    ('projectile/shotgun/pump/combat/shorty', 'VgGunCombatShorty', {'pump': 'sound/weapons/shotgunpump.ogg'}),
    ('projectile/shotgun/pump/combat/pistol', 'VgGunShotgunPistol', {'pump': 'sound/weapons/shotgunpump.ogg'}),
    ('projectile/shotgun/doublebarrel', 'VgGunDoubleBarrel', {}),
    ('projectile/shotgun/doublebarrel/sawnoff', 'VgGunSawnOff', {}),
    ('projectile/shotgun/nt12', 'VgGunNT12',
     {'icon': {'magStates': {4: '-mag-4', 20: '-drum-20'}, 'noMag': '-m', 'empty': '-e'}}),
    # Rifles.
    ('projectile/mosin', 'VgGunMosin', {'pump': 'sound/weapons/mosinreload.ogg'}),
    ('projectile/mosin/obrez', 'VgGunObrez', {'pump': 'sound/weapons/mosinreload.ogg'}),
    # The Hecate: wielded to fire, which doubles the view (its scope) and slows to a crawl (attack_self()).
    ('projectile/hecate', 'VgGunHecate', {'wield': {'held64': 'hecate', 'zoom': 2, 'slowdown': [2, 10],
                                                    'keepWhenDropped': True}}),
    ('projectile/hecate/hunting', 'VgGunHuntingRifle', {'wield': {'zoom': 1.5, 'scope': True, 'keepOnUse': True},
                                                        'pump': 'sound/weapons/hunting_slide.ogg',
                                                        # AttachOverlays()
                                                        'scope': 'hf_scope',
                                                        # bullet_hitting()
                                                        'vgGun': {'noStunOnHumans': True, 'animalDamage': 6}}),
    # Launchers and the rest.
    ('projectile/flare', 'VgGunFlare', {}),
    ('projectile/flare/syndicate', 'VgGunFlareSyndicate', {}),
    ('projectile/rocketlauncher', 'VgGunRocketLauncher', {}),
    ('projectile/rocketlauncher/nanotrasen', 'VgGunRocketLauncherNT', {}),
    # The oddities that are still plain guns.
    ('projectile/russian', 'VgGunRussianRevolver', {'revolver': 1}),
    ('projectile/roulette_revolver', 'VgGunRouletteRevolver', {'roulette': True, 'sound': 'sound/weapons/Gunshot.ogg'}),
    ('gatling', 'VgGunGatling', {'basic': 'bullet/gatling', 'sprite': 'minigun', 'held': 'minigun0',
                                    # MINIGUN_SLOWDOWN_NONWIELDED, MINIGUN_SLOWDOWN_WIELDED
                                    'wield': {'held': 'minigun1', 'slowdown': [1.4, 8]},
                                    # Fire(): rounds_per_burst, sleep(1) apart; a casing thrown out for each.
                                    'burst': {'shots': 4, 'interval': 0.1, 'casing': 'VgCasingGatling'},
                                    'icon': {'state': 'minigun'}, 'percentStep': 25}),
]

def mode(name, proj, cost, sound, state=None, switch=None):
    return {'name': name, 'proj': proj, 'cost': cost, 'sound': f'sound/weapons/{sound}.ogg', 'state': state,
            'switch': f'sound/weapons/egun_toggle_{switch}.ogg' if switch else None}


# ENERGY rows: (vg13 path under /obj/item/weapon/gun, entity id, options). The cell, the cost of a shot, the projectile,
# self-recharging and the charge states ("[state][charge]" where the sheet has them) come from the DM. Options:
#     modes       vg13 attack_self(): the firing modes in order, the first being the one it starts in
#     quarters    the charge shows in quarters (the nuclear gun's overlays, composited onto the gun here)
#     sprite, held, name, desc, components    as above
# Left for later: laser tag (the game and its vests), the temperature gun (its settings window), the kinetic
# accelerators, Mr. Laser (a bullet that creeps and bounces), the staffs and wands, and the toys.
ENERGY = [
    ('energy/gun', 'VgGunEnergy', {'modes': [
        mode('stun', 'energy/electrode', 100, 'Taser', 'energystun', 'taser'),
        mode('kill', 'beam', 100, 'Laser', 'energykill', 'laser')]}),
    ('energy/gun/nuclear', 'VgGunNuclear', {'quarters': True, 'held': 'nucgunstun100', 'modes': [
        mode('stun', 'energy/electrode', 100, 'Taser', 'nucgunstun', 'taser'),
        mode('kill', 'beam', 100, 'Laser', 'nucgunkill', 'laser')]}),
    ('energy/taser', 'VgGunTaser', {}),
    ('energy/stunrevolver', 'VgGunStunRevolver', {}),
    ('energy/crossbow', 'VgGunCrossbow', {}),
    ('energy/crossbow/largecrossbow', 'VgGunCrossbowLarge', {}),
    ('energy/decloner', 'VgGunDecloner', {}),
    ('energy/radgun', 'VgGunRadgun', {}),
    # Lasers.
    ('energy/laser', 'VgGunLaser', {}),
    ('energy/laser/practice', 'VgGunLaserPractice', {}),
    ('energy/laser/retro', 'VgGunLaserRetro', {}),
    ('energy/laser/captain', 'VgGunLaserCaptain', {}),
    ('energy/laser/cannon', 'VgGunLaserCannon', {}),
    ('energy/laser/pistol', 'VgGunLaserPistol', {}),
    ('energy/laser/pistol/NT22L', 'VgGunNT22L', {}),
    ('energy/laser/rifle', 'VgGunLaserRifle', {}),
    ('energy/laser/rifle/syndie', 'VgGunLaserRifleSyndicate', {}),
    ('energy/laser/LaserAK', 'VgGunLaserAK', {}),
    ('energy/laser/blaster', 'VgGunBlaster', {}),
    ('energy/laser/liberator', 'VgGunLiberator', {}),
    ('energy/xray', 'VgGunXray', {}),
    # Plasma.
    ('energy/plasma/pistol', 'VgGunPlasmaPistol', {}),
    ('energy/plasma/light', 'VgGunPlasmaRifle', {}),
    ('energy/plasma/rifle', 'VgGunPlasmaCannon', {}),
    ('energy/plasma/MP40k', 'VgGunPlasmaMP40k', {}),
    # Pulse.
    ('energy/pulse_rifle', 'VgGunPulseRifle', {'modes': [
        mode('DESTROY', 'beam/pulse', 200, 'pulse'),
        mode('stun', 'energy/electrode', 100, 'Taser'),
        mode('kill', 'beam', 100, 'Laser')]}),
    ('energy/pulse_rifle/destroyer', 'VgGunPulseDestroyer', {}),
    ('energy/pulse_rifle/M1911', 'VgGunPulseM1911', {}),
    # Ion.
    ('energy/ionrifle', 'VgGunIonRifle', {}),
    ('energy/ionrifle/ioncarbine', 'VgGunIonCarbine', {}),
    ('energy/ionrifle/ioncarbine/ionpistol', 'VgGunIonPistol', {}),
    # The greys' disintegrators.
    ('energy/smalldisintegrator', 'VgGunDisintegrator', {'modes': [
        mode('scorch', 'beam/scorchray', 100, 'ray1', 'disintegratorscorch', 'taser'),
        mode('microwave', 'energy/microwaveray', 100, 'ray2', 'disintegratormicrowave', 'laser')]}),
    ('energy/heavydisintegrator', 'VgGunDisintegratorHeavy', {'modes': [
        mode('immolate', 'beam/scorchray/immolationray', 50, 'ray1', 'heavydisintegratorimmolate', 'taser'),
        mode('scramble', 'energy/scramblerray', 50, 'ray2', 'heavydisintegratorscramble', 'laser')]}),
    ('energy/advdisintegrator', 'VgGunDisintegratorAdvanced', {}),
    # Worked by hand.
    ('energy/gatling', 'VgGunGatlingLaser', {'held': 'minigun_laser0',
                                             'wield': {'held': 'minigun_laser1', 'slowdown': [1.4, 8]}, 'burst': {
        'shots': 10, 'endSound': 'sound/weapons/gatling_energy_end.ogg',
        'altGunshot': 'sound/weapons/gatling_energy_alt.ogg', 'altEndSound': 'sound/weapons/gatling_energy_alt_end.ogg'},
        'powerMeter': True}),
    ('energy/gatling/rusty', 'VgGunGatlingLaserRusty', {'held': 'minigun_laser0',
                                                        'wield': {'held': 'minigun_laser1', 'slowdown': [1.4, 8]}, 'burst': {
        'shots': 10, 'endSound': 'sound/weapons/gatling_energy_end.ogg',
        'altGunshot': 'sound/weapons/gatling_energy_alt.ogg', 'altEndSound': 'sound/weapons/gatling_energy_alt_end.ogg'},
        'powerMeter': True}),
    # vg13 update_icon(): empty, something, full.
    ('energy/bison', 'VgGunBison', {'handPump': 200, 'chargeStep': 50}),
    # AltClick(): sound/misc/click.ogg (44.1 kHz) played at 30000 or 55000 Hz, to the holder alone.
    ('energy/shotgun', 'VgGunEnergyShotgun', {
        'pump': 'sound/weapons/shotgunpump.ogg', 'modeAlt': True, 'pumpedOverlay': 'eshotgun-pumped', 'modes': [
            dict(mode('HUNTER', 'energy/electrode/fast', 100, 'Gunshot_smg'), switch='sound/misc/click.ogg', switchPitch=0.68),
            dict(mode('SWEEPER', 'energy/electrode/scatter', 100, 'Gunshot_smg'), switch='sound/misc/click.ogg',
                 switchPitch=1.25)]}),
]

# Types that stand in for another in the item table the map, locker and outfit tools read (paths under /obj/item):
# what sets them apart isn't ported.
SAME_AS = {
}

# vg13's boxes of shells are re-skins of SS14's shell boxes (Tools/_VG/items/reskin.yml), filled with vg13's shells.
ITEMS = {
    '/obj/item/weapon/storage/box/lethalshells': 'VgBoxSlugShells',
    '/obj/item/weapon/storage/box/stunshells': 'VgBoxStunShells',
    '/obj/item/weapon/storage/box/dartshells': 'VgBoxDartShells',
}

# Projectile types vg13 defines only by a proc: they inherit everything else.
PROC_ONLY_PROJECTILES = ['ion/small']

# Rounds not ported: their projectiles do things that aren't.
SKIP_CASINGS = {
    'energy/kinetic', 'invisible', 'a12mm/bounce', 'c380auto/pepperball',
    'rocket_rpg/cluwne', 'rocket_rpg/cow', 'rocket_rpg/goblin', 'rocket_rpg/mouse', 'rocket_rpg/pie', 'rocket_rpg/pizza',
    'rocket_rpg/nikita',
    'shotgun/concussiveblast', 'shotgun/dragonsbreath', 'shotgun/duckshot', 'shotgun/fakebeanbag', 'shotgun/fanshot',
    'shotgun/fanshot/super', 'shotgun/fanshot/super/syndie', 'shotgun/pepperball', 'shotgun/frag',
}

CASINGS = {
    # The rocket is the round: nothing is left to eject.
    'rocket_rpg': {'deleteOnSpawn': True, 'size': 'Normal'},
    'rocket_rpg/blank': {'deleteOnSpawn': True, 'size': 'Normal'},
    'rocket_rpg/emp': {'deleteOnSpawn': True, 'size': 'Normal'},
    'rocket_rpg/stun': {'deleteOnSpawn': True, 'size': 'Normal'},
    'rocket_rpg/lowyield': {'deleteOnSpawn': True, 'size': 'Normal'},
    'rocket_rpg/extreme': {'deleteOnSpawn': True, 'size': 'Normal'},
}

SKIP_STORAGE = {
    'magazine/lawgiver', 'magazine/lawgiver/demolition', 'magazine/lawgiver/honkgiver',
    'magazine/lawgiver/honkgiver/ultimate', 'magazine/invisible', 'speedloader/energy', 'speedloader/c38/cyborg',
    'speedloader/shotgun/loaded',
}

STORAGE = {
    # vg13 never sets its ammo type: it takes any 12 gauge shell and starts empty.
    'speedloader/shotgun': {'caliber': 'GAUGE12', 'empty': True},
}

# Projectiles, by path under /obj/item/projectile. parent: the SS14 entity it's built on; state: the picture when the
# type's own icon_state isn't one; spread: a shell that throws several projectiles; components: more components.
PROJECTILES = {
    'bullet/buckshot': {'spread': {'proto': 'bullet/pellet', 'count': 9, 'angle': 20}},
    # vg13 OnFired(): the SWEEPER electrode splits in three on the way out.
    'energy/electrode/scatter': {'spread': {'proto': 'energy/electrode', 'count': 3, 'angle': 30}},
    'bullet/hecate': {'state': 'hecate'},
    'bullet/gatling': {'state': 'minigun'},
    'flare': {'unshaded': True, 'components': [{'type': 'IgniteOnCollide', 'fireStacks': 1},
                                               {'type': 'PointLight', 'radius': 4, 'energy': 3, 'color': '#ff6633'}]},
    'rocket': {'components': [{'type': 'VgExplodeOnHit', 'devastation': 1, 'heavy': 3, 'light': 5}]},
    'rocket/lowyield': {'components': [{'type': 'VgExplodeOnHit', 'devastation': -1, 'heavy': 0, 'light': 3}]},
    'rocket/lowyield/extreme': {'components': [{'type': 'VgExplodeOnHit', 'devastation': 7, 'heavy': 14, 'light': 28}]},
    'rocket/blank/emp': {'components': [{'type': 'VgExplodeOnHit', 'empHeavy': 3, 'empLight': 5}]},
    # vg13 empulse(heavy, light) where it lands.
    'ion': {'components': [{'type': 'VgExplodeOnHit', 'empHeavy': 1, 'empLight': 1}]},
    'ion/small': {'components': [{'type': 'VgExplodeOnHit', 'empHeavy': 0, 'empLight': 1}]},
    # The heat ray: through every mob on its line (kill_count: 100 tiles), drawn with vg13's ray.
    'beam/bison': {'components': [
        {'type': 'VgHitscanPierce'},
        {'type': 'HitscanBasicRaycast', 'maxDistance': 100},
        {'type': 'HitscanBasicVisuals',
         'muzzleFlash': {'sprite': '_VG/obj/lightning.rsi', 'state': 'heatraystart'},
         'travelFlash': {'sprite': '_VG/obj/lightning.rsi', 'state': 'heatray'},
         'impactFlash': {'sprite': '_VG/obj/lightning.rsi', 'state': 'heatrayend'}}]},
    'beam/lightlaser': {'parent': 'RedLightLaser'},
    # on_hit() and to_bump() overrides.
    'energy/rad': {'radScramble': True},
    'energy/scramblerray': {'scramblerRay': True},
    'beam/humanelaser': {'humanDamage': 10},
    'beam/weaklaser': {'parent': 'RedLightLaser'},
    'beam/weakerlaser': {'parent': 'RedLightLaser'},
    'beam/practice': {'parent': 'RedLaserPractice'},
    'beam/captain': {'parent': 'RedMediumLaser'},
    'beam/heavylaser': {'parent': 'RedHeavyLaser'},
    'beam/xray': {'parent': 'XrayLaser'},
    'beam/pulse': {'parent': 'Pulse'},
}
