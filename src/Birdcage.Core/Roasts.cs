namespace Birdcage.Core;

public static class Roasts
{
    public static readonly IReadOnlyList<string> BlockedPageHeadlines =
    [
        "NOPE. X IS IN THE CAGE.",
        "STEP AWAY FROM THE SLOP TROUGH.",
        "YOUR AGENT IS WORKING. WHY AREN'T YOU?",
        "CAUGHT ALT-TABBING IN 4K.",
        "NOT TODAY, DOPAMINE GOBLIN.",
    ];

    public static readonly IReadOnlyList<string> BlockedPageSubtitles =
    [
        "The agent is taking 14 whole seconds to run tests. Sit with your thoughts like a normal human.",
        "Nothing on x.com has ever helped you finish a single goal on your list below.",
        "Close the tab. Drink some water. Read a line of code. Literally stare at the ceiling.",
        "You literally installed this app to stop yourself from doing the exact thing you just did.",
        "Spoiler alert: everyone on X is still arguing about the same three things from yesterday.",
        "Reflexive Alt-Tab detected. Your prefrontal cortex has been notified.",
        "Imagine explaining to your future self that you missed your goals to read reply guys.",
    ];

    public static readonly IReadOnlyList<string> Stage1Roasts =
    [
        "Oh, did the agent pause for 12 seconds? Better immediately flood your brain with engagement bait.",
        "You're really clicking 'Unblock' right now? Look at your goals below. Look them in the eye.",
        "Weak. Truly inspiring levels of lack of impulse control.",
        "There is a 99.4% chance that whatever you're about to read on X will make you dumber and slightly angrier.",
        "Ah yes, 'just a quick check' — the three most expensive words in software engineering.",
    ];

    public static readonly IReadOnlyList<string> Excuses =
    [
        "My agent is running and I cannot sit with my own thoughts for 15 seconds",
        "I have deluded myself into thinking scrolling X counts as 'work' or 'research'",
        "Someone might be wrong on the internet and only I can save them",
        "I'm genuinely done with my goals for today (narrator: he was not)",
    ];

    public static readonly IReadOnlyList<string> Confessions =
    [
        "I am abandoning my actual goals because waiting twenty seconds for an agent broke my brain and I need the timeline slot machine.",
        "Nothing on x.com has ever helped me ship anything, yet here I am crawling back like a Victorian orphan begging for engagement bait.",
        "I admit that Alt-Tabbing to Twitter is a nervous tic, not a strategy, and I am choosing brainrot over finishing what I started today.",
        "My agents are working harder than I am right now, and instead of reviewing their work or taking a breath, I am begging a system tray app for tweets.",
    ];

    public static readonly IReadOnlyList<string> DodgeButtonLabels =
    [
        "I need tweets",
        "Feed me slop",
        "Yes, I'm weak",
        "One quick scroll",
        "Open the slop trough",
    ];

    public static readonly IReadOnlyList<string> DodgeTaunts =
    [
        "Click the tiny button 5 times to prove how desperate you are for hot takes.",
        "1/5 — Look at you chasing dopamine around a 480px box.",
        "2/5 — Imagine if you put this much effort into your actual goals.",
        "3/5 — Your agent probably already finished while you were clicking this.",
        "4/5 — One more click and you lose another slice of self-respect.",
        "5/5 — Incredible commitment to procrastination. Moving on.",
    ];

    public static readonly IReadOnlyList<string> MathWrongRoasts =
    [
        "Wrong. Maybe stay off Twitter until the remaining neurons reboot.",
        "Nope. Fresh problem. Take a breath and actually use your brain.",
        "Not even close. Do you really think your brain is ready for X right now?",
        "Incorrect. Your math is suffering from timeline withdrawal.",
    ];

    public static readonly IReadOnlyList<(double Threshold, string Text)> HoldTicker =
    [
        (0.0, "Hold the button for 15 unbroken seconds while staring at your unfinished goals."),
        (2.5, "3s in... your agent is probably done by now. You can still let go."),
        (5.5, "6s in... literally go drink a glass of water instead of doing this."),
        (8.5, "9s in... you're really committing to this bit, huh."),
        (11.5, "12s in... three seconds left to walk away with your dignity intact."),
        (14.0, "14s... fine. You earned your slop."),
    ];

    public static readonly IReadOnlyList<string> BailoutPraise =
    [
        "Good call. Back to shipping.",
        "Dignity preserved. Go crush your goals.",
        "Impulse defeated. The timeline can wait.",
        "Rare W for the prefrontal cortex.",
    ];

    public static readonly IReadOnlyList<string> PartingShots =
    [
        "X is unblocked. Enjoy 45 minutes of people arguing about AI wrappers. You'll be back.",
        "Cage opened. May the hot takes be worth whatever you were supposed to finish today.",
        "Unblocked. Don't forget to lock the cage again once you remember why you hate that website.",
    ];

    public static T RandomFrom<T>(IReadOnlyList<T> list, Random? rng = null)
    {
        if (list.Count == 0)
        {
            throw new ArgumentException("List must not be empty.", nameof(list));
        }

        return list[(rng ?? Random.Shared).Next(list.Count)];
    }
}
