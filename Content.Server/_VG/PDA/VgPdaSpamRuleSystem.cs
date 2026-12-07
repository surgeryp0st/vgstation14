// SPDX-License-Identifier: AGPL-3.0-or-later
using Content.Server.StationEvents.Events;
using Content.Shared.Dataset;
using Content.Shared.GameTicking.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._VG.PDA;

/// <summary>
///     vg13 /datum/event/pda_spam (events/money_spam.dm): for 900 event ticks, each tick has a 2% chance of a spam
///     message to a random PDA with its messenger on.
/// </summary>
[RegisterComponent, Access(typeof(VgPdaSpamRuleSystem))]
public sealed partial class VgPdaSpamRuleComponent : Component
{
    /// <summary>vg13's event tick.</summary>
    [DataField]
    public TimeSpan TickInterval = TimeSpan.FromSeconds(2);

    /// <summary>vg13 prob(2) a tick.</summary>
    [DataField]
    public float Chance = 0.02f;

    public TimeSpan NextTick;
}

public sealed class VgPdaSpamRuleSystem : StationEventSystem<VgPdaSpamRuleComponent>
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private VgPdaSystem _pda = default!;

    private static readonly ProtoId<LocalizedDatasetPrototype> FemaleNames = "NamesFirstFemale";
    private static readonly ProtoId<LocalizedDatasetPrototype> LastNames = "NamesLast";

    protected override void Started(Entity<VgPdaSpamRuleComponent, GameRuleComponent> ent, ref GameRuleStartedEvent args)
    {
        base.Started(ent, ref args);
        ent.Comp1.NextTick = Timing.CurTime + ent.Comp1.TickInterval;
    }

    protected override void ActiveTick(EntityUid uid, VgPdaSpamRuleComponent comp, GameRuleComponent gameRule, float frameTime)
    {
        base.ActiveTick(uid, comp, gameRule, frameTime);
        if (Timing.CurTime < comp.NextTick)
            return;
        comp.NextTick += comp.TickInterval;
        if (!RobustRandom.Prob(comp.Chance))
            return;

        var viable = _pda.ViewablePdas();
        if (viable.Count == 0)
            return;
        var (sender, message) = Roll();
        _pda.ReceiveSpam(RobustRandom.Pick(viable), sender, message);
    }

    private string Pick(params string[] options) => RobustRandom.Pick(options);

    /// <summary>vg13's eight kinds of spam: who it claims to be from, and what it says.</summary>
    public (string Sender, string Message) Roll()
    {
        switch (RobustRandom.Next(1, 9))
        {
            case 1:
                return (Pick("MaxBet", "MaxBet Online Casino", "There is no better time to register", "I'm excited for you to join us"),
                    Pick("Triple deposits are waiting for you at MaxBet Online when you register to play with us.",
                        "You can qualify for a 200% Welcome Bonus at MaxBet Online when you sign up today.",
                        "Once you are a player with MaxBet, you will also receive lucrative weekly and monthly promotions.",
                        "You will be able to enjoy over 450 top-flight casino games at MaxBet."));
            case 2:
            {
                // vg13 pick(300;..., 200;..., 50;..., 50;..., 50;...).
                var roll = RobustRandom.Next(650);
                var sender = roll < 300 ? "QuickDatingSystem"
                    : roll < 500 ? "Find your russian bride"
                    : roll < 550 ? "Tajaran beauties are waiting"
                    : roll < 600 ? "Find your secret skrell crush"
                    : "Beautiful unathi brides";
                var first = Loc.GetString(RobustRandom.Pick(_proto.Index(FemaleNames).Values));
                var last = Loc.GetString(RobustRandom.Pick(_proto.Index(LastNames).Values));
                return (sender,
                    Pick("Your profile caught my attention and I wanted to write and say hello (QuickDating).",
                        $"If you will write to me on my email {first}@{last}.{Pick("ru", "ck", "tj", "ur", "nt")} I shall necessarily send you a photo (QuickDating).",
                        "I want that we write each other and I hope, that you will like my profile and you will answer me (QuickDating).",
                        "You have (1) new message!",
                        "You have (2) new profile views!"));
            }
            case 3:
                return (Pick("Galactic Payments Association", "Better Business Bureau", "Tau Ceti E-Payments", "Nanotrasen Finance Department", "Luxury Replicas"),
                    Pick("Luxury watches for Blowout sale prices!",
                        "Watches, Jewelry & Accessories, Bags & Wallets!",
                        "Deposit 100$ and get 300$ totally free!",
                        " 100K NT.|WOWGOLD õnly $89            <HOT>",
                        "We have been filed with a complaint from one of your customers in respect of their business relations with you.",
                        "We kindly ask you to open the COMPLAINT REPORT (attached) to reply on this complaint."));
            case 4:
                return (Pick("Buy Dr. Maxman", "Having dysfuctional troubles?"),
                    Pick("DR MAXMAN: REAL Doctors, REAL Science, REAL Results!",
                        "Dr. Maxman was created by George Acuilar, M.D, a CentComm Certified Urologist who has treated over 70,000 patients sector wide with 'male problems'.",
                        "After seven years of research, Dr Acuilar and his team came up with this simple breakthrough male enhancement formula.",
                        "Men of all species report AMAZING increases in length, width and stamina."));
            case 5:
                return ($"{Pick("Dr", "Crown prince", "King Regent", "Professor", "Captain")} {Pick("Robert", "Alfred", "Josephat", "Kingsley", "Sehi", "Zbahi")} {Pick("Mugawe", "Nkem", "Gbatokwia", "Nchekwube", "Ndim", "Ndubisi")}",
                    Pick($"YOUR FUND HAS BEEN MOVED TO {Pick("Salusa", "Segunda", "Cepheus", "Andromeda", "Gruis", "Corona", "Aquila", "Asellus")} DEVELOPMENTARY BANK FOR ONWARD REMITTANCE.",
                        "We are happy to inform you that due to the delay, we have been instructed to IMMEDIATELY deposit all funds into your account",
                        "Dear fund beneficiary, We have please to inform you that overdue funds payment has finally been approved and released for payment",
                        "Due to my lack of agents I require an off-world financial account to immediately deposit the sum of 1 POINT FIVE MILLION credits.",
                        "Greetings sir, I regretfully to inform you that as I lay dying here due to my lack ofheirs I have chosen you to receive the full sum of my lifetime savings of 1.5 billion credits"));
            case 6:
                return (Pick("Nanotrasen Morale Divison", "Feeling Lonely?", "Bored?", "www.wetskrell.nt"),
                    Pick("The Nanotrasen Morale Division wishes to provide you with quality entertainment sites.",
                        "WetSkrell.nt is a xenophillic website endorsed by NT for the use of male crewmembers among it's many stations and outposts.",
                        "Wetskrell.nt only provides the highest quality of male entertaiment to Nanotrasen Employees.",
                        "Simply enter your Nanotrasen Bank account system number and pin. With three easy steps this service could be yours!"));
            case 7:
                return (Pick("You have won free tickets!", "Click here to claim your prize!", "You are the 1000th vistor!", "You are our lucky grand prize winner!"),
                    Pick("You have won tickets to the newest ACTION JAXSON MOVIE!",
                        "You have won tickets to the newest crime drama DETECTIVE MYSTERY IN THE CLAMITY CAPER!",
                        "You have won tickets to the newest romantic comedy 16 RULES OF LOVE!",
                        "You have won tickets to the newest thriller THE CULT OF THE SLEEPING ONE!"));
            default:
                return ("Sponsored Content from " + Pick("*buzzFeed", "ViralBluespace", "Clickvox", "Daily Honk"),
                    Pick("This Assistant Died and Not a Word Was Said, Here’s Why",
                        "Five SME Setups That Will Make You Say, \"I Can't Believe That Works!\" (Number Four Will Shock You)",
                        "Is Your HoP A Traitor?... He Is, If He Does These Five Things. Click And Find Out!",
                        "These Scientists TRIPLED An Assistant's IQ - The Results Will Break Your Heart",
                        "Throw Away Your Slim-Belt! What This One Woman Did With a Plastic Bag Will Shock You!",
                        "Two Close Friends Went Exploring A Derelict Station. What They Found Is Chilling.",
                        "She Gave A Homeless Assistant A Free Meal, What Happened Next Is Incredible"));
        }
    }
}
