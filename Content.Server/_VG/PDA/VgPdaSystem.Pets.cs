// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Shared._VG.NanoUI;
using Robust.Shared.Random;

namespace Content.Server._VG.PDA;

// vg13 PDA/apps/games/spess pets.dm: Spess Pets, by Deity Link, based on Tamagotchi.
public sealed partial class VgPdaSystem
{
    public const string SpessPets = "spesspets";

    /// <summary>vg13 MAX_NAME_LEN.</summary>
    private const int PetNameLength = 26;

    // vg13 next_egg(): the eggs in order, and the name each starts with.
    private static readonly (string Race, string Name)[] PetEggs =
    {
        ("Corgegg", "Ianitchi"), ("Borgegg", "Borgitchi"), ("Chimpegg", "PunPunitchi"), ("Syndegg", "Nukitchi"),
    };

    // vg13 button_walk(): the areas a pet of each kind may want to visit.
    private static readonly Dictionary<string, string[]> PetWalks = new()
    {
        ["Corgegg"] = new[]
        {
            "/area/crew_quarters/bar", "/area/chapel/main", "/area/library", "/area/hydroponics", "/area/crew_quarters/kitchen",
            "/area/crew_quarters/hop",
        },
        ["Borgegg"] = new[]
        {
            "/area/crew_quarters/bar", "/area/maintenance/incinerator", "/area/engineering/atmos", "/area/hydroponics",
            "/area/storage/tech", "/area/storage/nuke_storage",
        },
        ["Chimpegg"] = new[]
        {
            "/area/crew_quarters/bar", "/area/crew_quarters/kitchen", "/area/science/xenobiology", "/area/science/telescience",
            "/area/science/robotics", "/area/science/test_area", "/area/maintenance/ghettobar",
        },
        ["Syndegg"] = new[]
        {
            "/area/crew_quarters/bar", "/area/storage/nuke_storage", "/area/derelict/ship", "/area/asteroid/clown",
            "/area/vox_trading_post", "/area/science/test_area", "/area/derelict", "/area/djstation",
        },
    };

    /// <summary>vg13 nanocoins_rates: dollars a nanocoin, set anew every 5 to 25 minutes.</summary>
    public float NanocoinRate { get; private set; } = 1;
    private TimeSpan _nanocoinChange;

    /// <summary>What a fight or a meeting comes to, two seconds later.</summary>
    private readonly List<(TimeSpan At, Action Run)> _petPending = new();

    private void ResetPets()
    {
        NanocoinRate = 1;
        _nanocoinChange = TimeSpan.Zero;
        _petPending.Clear();
    }

    private void PetUpdate()
    {
        var now = _timing.CurTime;

        // vg13 gameticker process().
        if (now > _nanocoinChange)
        {
            _nanocoinChange = now + TimeSpan.FromSeconds(_random.Next(300, 1501));
            NanocoinRate = _random.Next(1, 31) / 10f;
        }

        for (var i = _petPending.Count - 1; i >= 0; i--)
        {
            if (now < _petPending[i].At)
                continue;
            var run = _petPending[i].Run;
            _petPending.RemoveAt(i);
            run();
        }
    }

    private void PetData(Entity<VgPdaComponent> ent, Dictionary<string, object?> data)
    {
        var pet = ent.Comp.Pet;
        var images = new List<object?> { Image("spesspets_bg", 0, 0) };
        switch (pet.State)
        {
            case 0:
                images.Add(Image("spesspets_arrow_left", 0, 68, "eggPrev"));
                images.Add(Image("spesspets_arrow_right", 48, 68, "eggNext"));
                images.Add(Image("spesspets_egg0", 32, 32, "eggChose"));
                break;

            case 1:
                var egg = pet.Hatching > 1200 ? 3 : pet.Hatching > 600 ? 2 : pet.Hatching > 300 ? 1 : 0;
                images.Add(Image($"spesspets_egg{egg}", 32, 32));
                if (egg >= 2)
                    images.Add(Image("spesspets_hatch", 0, 64, "eggHatch"));
                break;

            case 2:
                if (pet.Hungry)
                    images.Add(Image("spesspets_hunger", 64, 32));
                if (pet.Dirty)
                    images.Add(Image("spesspets_dirty", 96, 32));
                if (pet.Hurt > 0)
                    images.Add(Image("spesspets_hurt", 128, 32));
                if (pet.AtWork > 0)
                    images.Add(Image("spesspets_mine", 32, 32));
                else
                {
                    images.Add(Image($"spesspets_{pet.Race}", 0, 0));
                    if (pet.Sleeping > 0)
                        images.Add(Image("spesspets_sleep", 32, 0));
                    else
                    {
                        images.Add(Image("spesspets_talk", 0, 96, "eggTalk"));
                        images.Add(Image("spesspets_walk", 32, 96, "eggWalk"));
                        if (pet.Hungry)
                            images.Add(Image("spesspets_feed", 64, 96, "eggFeed"));
                        if (pet.Dirty)
                            images.Add(Image("spesspets_clean", 96, 96, "eggClean"));
                        if (pet.Hurt > 0)
                            images.Add(Image("spesspets_heal", 0, 112, "eggHeal"));
                        images.Add(Image("spesspets_fight", 32, 112, "eggFight"));
                        images.Add(Image("spesspets_visit", 64, 112, "eggVisit"));
                        if (pet.Level >= 16)
                            images.Add(Image("spesspets_work", 96, 112, "eggWork"));
                    }
                }
                if (pet.Coins > 0)
                {
                    images.Add(Image("spesspets_rate", 128, 96, "eggRate"));
                    images.Add(Image("spesspets_cash", 128, 112, "eggCash"));
                }
                break;
        }

        data["images"] = images;
        data["petName"] = pet.Name;
        data["level"] = pet.Level;
        data["naming"] = pet.State == 0 && pet.Naming;
        data["spoken"] = pet.Spoken;
        data["spokenBy"] = pet.SpokenBy;
        data["spokenItalic"] = pet.SpokenItalic;
        data["coins"] = pet.Coins;
    }

    private void PetAction(Entity<VgPdaComponent> ent, ref VgNanoActionEvent args)
    {
        var pet = ent.Comp.Pet;
        var awake = pet.State == 2 && pet.AtWork == 0 && pet.Sleeping == 0;
        switch (args.Action)
        {
            case "eggPrev" or "eggNext" when pet.State == 0:
                var at = Array.FindIndex(PetEggs, e => e.Race == pet.Race) + (args.Action == "eggNext" ? 1 : PetEggs.Length - 1);
                (pet.Race, pet.Name) = PetEggs[at % PetEggs.Length];
                pet.Say(pet.Race);
                break;

            // vg13 asks for the name in a dialog and then whether you are sure; here the name is asked under the picture.
            case "eggChose" when pet.State == 0:
                pet.Naming = !pet.Naming;
                break;

            case "eggName" when pet.State == 0 && args.TryGetString("name", out var name):
                name = name.Trim();
                if (name.Length > PetNameLength)
                    name = name[..PetNameLength];
                if (name.Length == 0)
                    break;
                pet.Name = name;
                pet.Naming = false;
                pet.State = 1;
                pet.Hatching = 1;
                pet.Say(string.Empty);
                pet.NextTick = _timing.CurTime + TimeSpan.FromSeconds(1);
                _playing.Add(ent);
                break;

            case "eggHatch" when pet.State == 1 && pet.Hatching > 600:
                pet.State = 2;
                pet.Level = 1;
                pet.Say($"{pet.Name} is born!");
                break;

            case "eggTalk" when awake:
                pet.Say(PetTalk(pet), pet: true);
                break;

            case "eggWalk" when awake:
                PetWalk(ent);
                break;

            case "eggFeed" when awake && pet.Hungry:
                pet.Hungry = false;
                var food = pet.Race switch
                {
                    "Borgegg" => _random.Pick(new[] { "bolts", "oil" }),
                    "Chimpegg" => _random.Pick(new[] { "bananas", "nuts" }),
                    "Syndegg" => _random.Pick(new[] { "syndie-cakes", "busta-nuts" }),
                    _ => _random.Pick(new[] { "meat", "bones" }),
                };
                pet.Say($"You feed {pet.Name} some {food}!");
                if (pet.Level is >= 1 and <= 5)
                    pet.Exp += 900;
                break;

            case "eggClean" when awake && pet.Dirty:
                pet.Dirty = false;
                pet.Say($"You clean up {pet.Name}!");
                break;

            case "eggHeal" when awake && pet.Hurt > 0:
                pet.Hurt = 0;
                pet.Say($"You bandage up {pet.Name}!");
                break;

            case "eggFight" when awake:
                PetFight(ent);
                break;

            case "eggVisit" when awake:
                PetVisit(ent);
                break;

            case "eggWork" when awake && pet.Level >= 16:
                if (pet.Hungry)
                    pet.Say($"{pet.Name} cannot go to work without having lunch first!");
                else if (pet.Dirty)
                    pet.Say($"{pet.Name} cannot go to work without taking a shower first!");
                else if (pet.Hurt > 0)
                    pet.Say($"{pet.Name} cannot go to work without getting some medical assistance first!");
                else
                {
                    pet.Say($"{pet.Name} just left for work!");
                    pet.AtWork = 600;
                }
                break;

            case "eggRate" when pet.State == 2 && pet.Coins > 0:
                pet.Say($"At the current rates you will get {NanocoinRate:0.#} dollars per nanocoins.", italic: true);
                break;

            case "eggCash" when pet.State == 2 && pet.Coins > 0:
                PetCash(ent);
                break;
        }
    }

    /// <summary>vg13 game_tick(): once a second from the moment the egg is chosen until the pet dies.</summary>
    private void PetTick(Entity<VgPdaComponent> ent)
    {
        var pet = ent.Comp.Pet;
        pet.NextTick = _timing.CurTime + TimeSpan.FromSeconds(1);

        if (pet.State == 1)
        {
            pet.Hatching++;
            pet.Say(pet.Hatching > 1200 ? "Help him hatch already you piece of fuck!"
                : pet.Hatching > 600 ? "Looks like the pet is trying to hatch from the egg!"
                : pet.Hatching > 300 ? "Did the egg just move?"
                : "The egg stands still.");
        }
        else if (pet.State == 2)
        {
            if (pet.AtWork > 0)
            {
                pet.AtWork--;
                if (--pet.NextCoin <= 0)
                {
                    pet.Coins++;
                    pet.NextCoin = pet.Happy > 0 ? _random.Next(5, 8) : _random.Next(10, 16);
                }
                if (pet.AtWork == 0)
                    pet.Sleeping = 600;
            }

            if (pet.Sleeping > 0)
                pet.Sleeping--;
            if (pet.Happy > 0)
            {
                pet.Happy--;
                pet.TotalHappiness++;
            }
            if (pet.Hungry)
                pet.TotalHunger++;
            if (pet.Dirty)
                pet.TotalDirty++;

            if (pet.Hurt > 0 && ++pet.Hurt >= 600)
                pet.State = 3;

            if (!pet.Dirty)
                pet.Exp += (pet.Happy > 0 ? 2f : 1f) / (pet.Hurt > 0 ? 2 : 1);

            if (pet.Exp > 900)
            {
                pet.Level++;
                pet.Exp = 0;
                if (pet.Level >= 50)
                    pet.State = 3;
            }
        }

        if (ent.Comp.CurrentApp == SpessPets)
            _nano.Update(ent);
    }

    /// <summary>vg13 button_talk().</summary>
    private string PetTalk(VgSpessPet pet)
    {
        string[] lines = (pet.Race, pet.Level) switch
        {
            ("Corgegg", <= 5) => new[] { "woof", "arf", "nuff", "awoo" },
            ("Corgegg", <= 10) => new[] { "I wuf U", pet.Dirty ? "I made that for you" : "Arf Arf Arf", "I wanna walk", "Awooo" },
            ("Corgegg", <= 15) => new[]
            {
                "Who you woofing to?", pet.Hurt > 0 ? "Tis but a scratch" : "Grrrr",
                pet.Happy > 0 ? "I feel like a million bones" : "Gimme something to rip apart", "Ian is my idol",
            },
            ("Corgegg", <= 48) => new[]
            {
                "Woof sweet Woof", "The days come and go, and I'm just here, woofing", "I should buy a house",
                "Ouaf! Wan! I can woof in 36 different languages!",
            },
            ("Corgegg", _) => new[] { "so tired", "I need some sleep" },

            ("Borgegg", <= 5) => new[] { "beebeep", "ping", "beep boop", "buzz" },
            ("Borgegg", <= 10) => new[] { "Hello World!", pet.Dirty ? "out, poop" : "bebop!", "squigity giggity", "Am I cute?" },
            ("Borgegg", <= 15) => new[]
            {
                "Imma cut you", pet.Hurt > 0 ? "Minor dents aquired" : "*buzzing loudly*",
                pet.Happy > 0 ? "*beeping loudly*" : "c'mon, emmag me", "ur the autistic one",
            },
            ("Borgegg", <= 48) => new[] { "I built that", "I'm gonna be a station AI someday", "Can I come outside?", "Hello World()" },
            ("Borgegg", _) => new[] { "Goodnight World", "Shutting down" },

            ("Chimpegg", <= 5) => new[] { "ook", "ooki", "eek", "ook?" },
            ("Chimpegg", <= 10) => new[] { "U got a banana?", pet.Dirty ? "Imma throw me poop at 'em" : "Ook? Ook!", "Dem balls" },
            ("Chimpegg", <= 15) => new[]
            {
                "You lookin for monkey trabble?", pet.Hurt > 0 ? "Dun look at me!" : "Come on look at me!",
                pet.Happy > 0 ? "I feel like a million bananas" : "Oooooooki!", "Later I'll be an astrochimp",
            },
            ("Chimpegg", <= 48) => new[]
            {
                "Good ta see ya", "I gat sam spare banana juice, let's throw da paaty", "What does Ook mean anyway? Out-Of-Karakter?",
            },
            ("Chimpegg", _) => new[] { "don't wake me up", "I'll be gone soon" },

            (_, <= 5) => new[] { "arrr", "errr", "newkemm", "madabone?" },
            (_, <= 10) => new[] { "Are u valeed", pet.Dirty ? "Nuclear Poop Emergency" : "Im a big guy!", "Look at dis" },
            (_, <= 15) => new[]
            {
                "I'm gonna become a cop, the newer kind of cops.", pet.Hurt > 0 ? "Fetch some gauze" : "Pow Pow",
                pet.Happy > 0 ? "I like my stations in pieces" : "Gotta get da deesk!", "Red suits me so well",
            },
            (_, <= 48) => new[] { "Alright! Let's get started", "I'm saving cash for a Mauler", "See the galaxy, Take down Megacorps!" },
            _ => new[] { "never say die", "I will be back" },
        };
        return _random.Pick(lines);
    }

    /// <summary>vg13 button_walk(): the pet wants to see an area; press again there. It picks another after an hour.</summary>
    private void PetWalk(Entity<VgPdaComponent> ent)
    {
        var pet = ent.Comp.Pet;
        var now = _timing.CurTime;
        if (pet.WalkTarget == null || now - pet.WalkStart > TimeSpan.FromHours(1))
        {
            // vg13 locate()s the area; here it is one of those the maps have.
            var names = PetWalks[pet.Race].Select(_areas.FindArea).Where(a => a != null).Select(a => a!.Name).ToList();
            if (names.Count == 0)
                return;
            pet.WalkStart = now;
            pet.WalkTarget = _random.Pick(names);
        }
        else if (_areas.GetArea(ent)?.Name == pet.WalkTarget)
        {
            pet.Exp += 900;
            pet.Happy = Math.Max(300, pet.Happy);
            pet.WalkCompleted++;
            pet.Say($"{pet.Name} happily looks around {pet.WalkTarget}!");
            pet.WalkTarget = null;
            return;
        }
        pet.Say($"Looks like {pet.Name} wants to go visit {pet.WalkTarget}!");
    }

    /// <summary>vg13: PDAs within three tiles with a hatched pet that this one hasn't met in the last ten minutes.</summary>
    private List<Entity<VgPdaComponent>> PetsNear(Entity<VgPdaComponent> ent, Dictionary<EntityUid, TimeSpan> met)
    {
        var result = new List<Entity<VgPdaComponent>>();
        var here = _transform.GetMapCoordinates(ent);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<VgPdaComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (uid == ent.Owner || !comp.Apps.Contains(SpessPets) || comp.Pet.State != 2)
                continue;
            if (met.TryGetValue(uid, out var last) && now - last < TimeSpan.FromMinutes(10))
                continue;
            var there = _transform.GetMapCoordinates(uid);
            var offset = there.Position - here.Position;
            if (there.MapId == here.MapId && MathF.Max(MathF.Abs(offset.X), MathF.Abs(offset.Y)) < 3.5f)
                result.Add((uid, comp));
        }
        return result;
    }

    private void PetLater(Entity<VgPdaComponent> ent, Entity<VgPdaComponent>? other, Action run)
    {
        _petPending.Add((_timing.CurTime + TimeSpan.FromSeconds(2), () =>
        {
            if (Deleted(ent) || other is { } o && Deleted(o))
                return;
            run();
            _nano.Update(ent);
            if (other is { } second)
                _nano.Update(second);
        }));
    }

    /// <summary>vg13 button_fight(): against a pet nearby, or a wild animal.</summary>
    private void PetFight(Entity<VgPdaComponent> ent)
    {
        var pet = ent.Comp.Pet;
        var teen = pet.Level is >= 11 and <= 15;
        var chance = 50 + (teen ? 15 : 0) - (pet.Hurt > 0 ? 15 : 0);

        var near = PetsNear(ent, pet.Challenged);
        if (near.Count > 0)
        {
            var other = _random.Pick(near);
            var foe = other.Comp.Pet;
            pet.Challenged[other] = _timing.CurTime;
            pet.Say($"{pet.Name} runs accross {foe.Name} (level {foe.Level})");
            foe.Say($"{foe.Name} runs accross {pet.Name} (level {pet.Level})");
            _nano.Update(other);

            // vg13 takes the level bonus back off against another pet.
            if (teen)
                chance -= 15;
            PetLater(ent, other, () =>
            {
                if (_random.Prob(chance / 100f))
                {
                    pet.Say($"{pet.Name} has defeated {foe.Name}!");
                    pet.Happy = 1200;
                    if (pet.Level is >= 11 and <= 15)
                        pet.Exp += 900;
                    foe.Say($"{foe.Name} has lost to the enemy!");
                    foe.Hurt = Math.Max(1, foe.Hurt);
                }
                else
                {
                    pet.Say($"{pet.Name} has lost to {foe.Name}!");
                    pet.Hurt = 1;
                    foe.Say($"{foe.Name} has defeated {pet.Name}!");
                    foe.Happy = 1200;
                    if (foe.Level is >= 11 and <= 15)
                        foe.Exp += 900;
                }
            });
            return;
        }

        var enemy = _random.Next(pet.Level - 3, pet.Level + 4);
        pet.Say($"{pet.Name} runs accross a level {enemy} enemy {_random.Pick(new[] { "mouse", "spider", "bee", "carp" })}");
        chance = Math.Clamp(chance + (pet.Level - enemy) * 2, 0, 100);
        PetLater(ent, null, () =>
        {
            if (_random.Prob(chance / 100f))
            {
                pet.Say($"{pet.Name} has defeated the enemy!");
                pet.Happy = 600;
                if (pet.Level is >= 11 and <= 15)
                    pet.Exp += 900;
            }
            else
            {
                pet.Say($"{pet.Name} has lost to the enemy!");
                pet.Hurt = Math.Max(1, pet.Hurt);
            }
        });
    }

    /// <summary>vg13 button_visit(): meeting a pet nearby.</summary>
    private void PetVisit(Entity<VgPdaComponent> ent)
    {
        var pet = ent.Comp.Pet;
        var near = PetsNear(ent, pet.Visited);
        if (near.Count == 0)
        {
            pet.Say("There is no one to meet nearby.");
            return;
        }

        var other = _random.Pick(near);
        var guest = other.Comp.Pet;
        pet.Visited[other] = _timing.CurTime;
        pet.Say($"{pet.Name} meets {guest.Name}");
        guest.Say($"{guest.Name} meets {pet.Name}");
        _nano.Update(other);

        // vg13 adds the level bonus twice.
        var chance = 50 + (pet.Level is >= 6 and <= 10 ? 30 : 0) + (pet.Race == guest.Race ? 20 : 0);
        PetLater(ent, other, () =>
        {
            if (_random.Prob(Math.Min(chance, 100) / 100f))
            {
                pet.Say($"{pet.Name} and {guest.Name} are getting along nicely!");
                guest.Say($"{guest.Name} and {pet.Name} are getting along nicely!");
                pet.Exp += 900;
                guest.Exp += 900;
            }
            else
            {
                pet.Say($"{pet.Name} and {guest.Name} are shouting at each other!");
                guest.Say($"{guest.Name} and {pet.Name} are shouting at each other!");
            }
        });
    }

    /// <summary>vg13 button_cash(): the nanocoins, at the current rate, to the bank account of the ID in the PDA.</summary>
    private void PetCash(Entity<VgPdaComponent> ent)
    {
        var pet = ent.Comp.Pet;
        if (IdOf(ent) is not { } id)
        {
            pet.Say("Insert an ID card linked to collect the nanocoins at the current rates.", italic: true);
            return;
        }
        if (_economy.GetCardAccount(id) is not { } bank)
        {
            pet.Say("Unable to access account. Either its security settings don't allow remote checking or the account is nonexistent.", italic: true);
            return;
        }

        // vg13 nano2dollar().
        var amount = (int) MathF.Floor(pet.Coins * NanocoinRate);
        pet.Say($"Transferring all nanocoins to {bank.OwnerName}'s bank account.", italic: true);
        bank.Money += amount;
        _economy.Log(bank, $"Nanocoin Transfer (from Spess Pets({pet.Name}))", amount, "Nanocoin Mines", $"{bank.OwnerName} (via Spess Pets({pet.Name}))");
        pet.Coins = 0;
    }
}
