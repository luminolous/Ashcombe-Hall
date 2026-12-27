namespace Ashcombe.Core
{
    /// <summary>
    /// In-game story text (English), verbatim from the Story Bible except the owner's lore of 2026-10-21: the Pallid
    /// Light serve the Abandoned through his fifth son, whose body is the Effigy; its eyes, each filled with a servant's
    /// soul, are the Volac; Thomas is the son's experiment in stone (the Watcher).
    /// </summary>
    public static class StoryText
    {
        // ---------- Intro (Story Bible: 3 text screens, then straight into the Foyer) ----------

        public const string IntroLetterPlace = "London, 9th July 1893.";
        public const string IntroLetter =
            "I have found it. The Pallid Light, who pray to the one they call the Abandoned, kept their Book at Ashcombe Hall, and the house still keeps it for them. " +
            "I am going in tomorrow night. If I do not write again within the week, come after me.\n\nFollow the rules. Not all of them.";
        public const string IntroLetterSign = "— E.V.";
        public const string IntroNarration =
            "She did not write again. Three months later, on the last night of October, you stand at the gates of Ashcombe Hall.";
        public const string IntroObjective = "Find the Liber Vinculorum. Find Eleanor. Get out unseen.";

        public const string RulesTitle = "Rules for the Keeper";

        public const string RulesCover =
            "RULES FOR THE KEEPER OF ASHCOMBE HALL\nTo be read once, and obeyed always.\n— By order of the Pallid Light.";

        public static readonly string[] Rules =
        {
            "Walk, never run, once the candles are lit. The Bound hear the floor long before they see you.",
            "Keep to the dark. The Bound see only what the light shows them.",
            "If a Watcher screams, every servant in the house will answer. Leave that room at once.",
            "The Bound remember the house as it should be. Close every door you open. Relight every candle you snuff.",
            "Should you be seen, hide in the nearest wardrobe and wait for the house to forget you.",
            "When a servant stops and turns its head, stand perfectly still. It will lose interest.",
        };

        public const string Rule7Torn = "(This page has been torn out.)";

        /// <summary>Handwritten on the back page: the Order's trap (Possessed ending).</summary>
        public const string Rule7Fake =
            "Should the Book leave the circle, read its final page aloud upon the circle, and the Bound shall obey you.";

        /// <summary>Shown once all five notes are found.</summary>
        public const string Rule7True =
            "The Book may be unmade only where it was made: upon the circle, in the order the servants were bound. Read nothing aloud.";

        public const int NoteCount = 5;

        public static readonly string[] NoteTitles =
        {
            "Note 1 — Corridor",
            "Note 2 — Kitchen",
            "Note 3 — Dining room",
            "Note 4 — Bedroom",
            "Note 5 — Bathroom",
        };

        public static readonly string[] Notes =
        {
            "14th July, 1893. The house is quieter than any house has a right to be. I followed the Keeper's rules to the letter, and the sixth nearly killed me. A servant stopped, turned its head, and I stood still as the book told me. It did not lose interest. It came closer. I ran, and it lost me only when the wall stood between us. Trust the walls, not the book.",
            "15th July. I hid in a wardrobe today, as the fifth rule says. The servant went straight to it, as though it knew. It does know. When they lose you, they search the places nearest to where they saw you last. I slipped out the far side of the pantry while it opened the doors. Whoever wrote these rules wanted the Keeper caught.\n\n" +
            // Not in the Bible (owner 2026-10-21): the riddle for the candles, the bedroom mirror and the Ritual door.
            "Four numbers open the door at the end of the corridor. The glass above the master's hearth keeps them, " +
            "and it will not speak while a single wick in this house is cold.",
            "17th July. The servants' ledger, hidden in the sideboard. Seven names, and beside four of them a mark in red ink: Ada Finch, housemaid, the candle. Samuel Reed, footman, the bell. Margaret Pryce, cook, the ladle. Thomas Hale, butler, the key. Bound in that order on the last night of October, 1871. Thomas fought them. He was bound last. Beside his name, in a later hand: \"Refused the eye. Given to the stone.\"",
            "19th July. Lord Ashcombe's desk. The Order never meant to protect the Book. The Book protects the Order. Every Keeper who follows the rules is caught, and every Keeper caught becomes another servant.\n\n" +
            "His papers name their master. The Pallid Light kneel to the Abandoned, and they answer to the fifth of his sons. " +
            "The son keeps a body in this house: the Effigy, one statue among many in the statue room. It once had many eyes. " +
            "Now it has none. Each eye was cut out and filled with a servant's soul, and the papers call what is left a Volac. " +
            "Those are the eyes that drift through these rooms. Thomas was the son's experiment: his soul went into the stone " +
            "gargoyle in the corridor, with one eye set in its face, to learn whether an eye could live in something that was " +
            "never alive. It can. What the son wants in exchange for his sight, the papers do not say.\n\n" +
            "Torn into the blotter, a scrap of the true seventh rule: \"...unmade only where it was made... in the order the servants were bound...\" The rest is ash.",
            "I do not know the date. My hands are cold and I cannot remember the colour of my front door. I can hear them calling me by a servant's name. If you are reading this, you came for me. Do not read the Book aloud. Whatever the last page promises, it is lying. Unmake it upon the circle, where it was made. Read nothing. Then run.",
        };

        public static string NoteId(int index) => $"Note{index + 1}";

        // ---------- The circle ----------

        /// <summary>The order the four servants were bound (Note 3): Ada, Samuel, Margaret, Thomas.</summary>
        public static readonly string[] BindingOrder = { "Candle", "Bell", "Ladle", "Key" };

        /// <summary>Seven plaques round the circle (one per bound servant): the four true ones and three decoys.</summary>
        public static readonly string[] CircleSigils = { "Bell", "Needle", "Key", "Broom", "Candle", "Lantern", "Ladle" };

        public const string BookTitle = "Liber Vinculorum";
        public const string ChoiceRead = "Read the final page aloud";
        public const string ChoiceUnmake = "Unmake the Book";
        public const string ChoiceLeave = "Step out of the circle";

        public const string ObjectiveFindBook = "Find the Liber Vinculorum.";
        public const string ObjectiveFindEleanor = "Find Eleanor.";
        public const string FoundEleanorId = "FoundEleanor";

        // ---------- Eleanor's card (lore item, owner 2026-10-26; not in the Bible) ----------

        public const string CardId = "EleanorCard";
        public const string CardTitle = "Eleanor's card";
        public const string CardText =
            "A member's card of the London Society for Psychical Enquiry, the corners worn soft in a coat pocket.\n\n" +
            "<b>Miss Eleanor Voss</b>\nInvestigator. Admitted 1889.\n\n" +
            "On the back, in pencil, in the same hand as the notes: \"If this is found in the house, I did not leave it.\"";
        public const string ObjectiveEscape = "Escape through the Foyer.";
        public const string ObjectiveEscapeOrUnmake = "Unmake the Book upon the circle, or escape through the Foyer.";
        public const string ObjectiveCollapse = "The house is falling. Get out through the Foyer.";
        public const string RulesId = "RulesBook";

        // ---------- Endings (Story Bible) ----------

        public const string ExitLocked = "I can't leave without the Book.";

        public static string EndingTitle(Ending e) => e switch
        {
            // Title case: the blackletter heading font is unreadable in capitals.
            Ending.Escape => "Escape",
            Ending.Truth => "Truth",
            _ => "Possessed",
        };

        public static string EndingSubtitle(Ending e) => e switch
        {
            Ending.Escape => "The Book Kept",
            Ending.Truth => "Unbound",
            _ => "The New Keeper",
        };

        /// <summary>Placeholder caption until the ending illustration exists (Tahap 8).</summary>
        public static string EndingIllustration(Ending e) => e switch
        {
            Ending.Escape => "The gates at night. The manor behind you, one window lit.",
            Ending.Truth => "Dawn over the ruins. Seven pale silhouettes of light, fading.",
            _ => "A page of the rule book, Rule 8 in your own handwriting.",
        };

        public const string EscapeText =
            "You reach the road before dawn, the Book heavy under your coat. It is proof enough to ruin every family in the Pallid Light. That night, in your rooms in London, you wake to the sound of footsteps in the hall. Slow. Careful. Walking, never running. The Book is open on your desk. You do not remember opening it.";

        /// <summary>Shown when the Book is unmade, before the house starts to fall.</summary>
        public const string TruthUnmadeText =
            "The last sigil sinks into the floor and the Book burns without fire. All through the house the Volac split open, and seven voices say their own names, one after another. The last of them is Eleanor's. The gargoyle in the corridor cracks in two, and somewhere in the house the Effigy screams and falls to dust. The walls of Ashcombe Hall begin to fold inward, and the house remembers only one rule now: no one leaves.";

        public const string TruthEndText =
            "By morning, Ashcombe Hall is a ruin. In the ashes lies a single page in Eleanor's hand: \"Thank you. We are going home.\"";

        public const string PossessedText =
            "You read the final page aloud, and the house goes silent. The Volac turn to you, waiting. Then you understand: they are not waiting for your orders. They are waiting for you to take your place. The next Keeper of Ashcombe Hall will find a new rule in the book, written in a familiar hand.\n\nRule 8. Do not read the final page.";

        public static string EndingText(Ending e) => e switch
        {
            Ending.Escape => EscapeText,
            Ending.Truth => TruthEndText,
            _ => PossessedText,
        };

        public const string CollapseDeath = "The house took you with it.";

        // ---------- Ending cutscene closing lines ----------
        public const string EndingCutscenePossessed1 = "Did it work? ...They're just staring at me.";
        public const string EndingCutscenePossessed2 = "Wait. Why can't I move?";
        public const string EndingCutsceneTruth = "Thank you, Yelena. We're going home.";
        public const string EndingCutsceneEscape = "I got out. So why does the book feel warm?";

        // ---------- Yelena's inner monologue (owner, 2026-12-27) ----------

        public const string ProtagonistLabel = "Yelena (You)";

        public const string DlgOpening = "The door latched behind me. Three months, Eleanor. You better still be here.";
        public const string DlgRulesClosed = "Not all of them, she wrote. She didn't say which ones.";
        public const string DlgFirstCandle = "The wax is cold. Nobody has lit these in a long time.";
        public const string DlgFirstVolacChase = "What in God's name is that? It saw me!";
        public const string DlgFirstVolacBurst = "God, my ribs. That thing burst right in my face.";
        public const string DlgNearMusicBox = "Who leaves a music box in the middle of a kitchen?";
        public const string DlgMusicBoxPlaying = "Oh, no. That carries down the whole corridor.";
        public const string DlgFirstWatcherScream = "Did that statue just scream? Everything in here is going to hear that.";
        public const string DlgNearCard = "Wait. That card by the sink, is that Eleanor's?";
        public const string DlgCardRead = "She never went anywhere without this. She never made it out.";
        public const string DlgSeeEleanor = "Wait. Is someone standing in that light?";
        public const string DlgEffigyAwake = "The lights just died. And something heavy is walking.";
        public const string DlgEffigyEmpowered = "Those footsteps are getting faster. It's furious.";
        public const string DlgEnterRitualWing = "It's freezing in here. This wasn't built for living in.";
        public const string DlgAllNotes = "So that's what they did to her. I can end this right here.";
        public const string DlgBookTakenReady = "I have it. Now I finish what Eleanor couldn't.";
        public const string DlgBookTaken = "I have it. I'm not staying another minute in this place.";
        public const string DlgCollapse = "The roof is coming down. Come on, Yelena, move!";
        public const string DlgLowBattery = "No, no, don't die on me now.";
        public const string DlgLowHealth = "Everything's spinning. Keep moving, just keep moving.";

        // ---------- First contact with Eleanor (reunion dialogue cutscene) ----------

        public const string EleanorLabel = "Eleanor";

        public readonly struct DialogueBeat
        {
            public readonly string Speaker;
            public readonly string Text;
            public readonly bool IsEleanor;

            public DialogueBeat(string speaker, string text, bool isEleanor)
            {
                Speaker = speaker;
                Text = text;
                IsEleanor = isEleanor;
            }
        }

        public static DialogueBeat[] EleanorReunionLines(bool hasBook) => new[]
        {
            new DialogueBeat(ProtagonistLabel, "Eleanor? Wait, don't pull away. Your hand is freezing.", false),
            new DialogueBeat(EleanorLabel, "Yelena. You really came after me.", true),
            new DialogueBeat(ProtagonistLabel, "Of course I did. Three months, and not a word. Come on, I'm getting you out of here.", false),
            new DialogueBeat(EleanorLabel, "I can't leave these walls anymore. The house already took most of me.", true),
            new DialogueBeat(ProtagonistLabel, "Don't say that. There has to be a way to break it.", false),
            new DialogueBeat(EleanorLabel,
                hasBook
                    ? "You already took the Liber Vinculorum. I can feel the house shaking from it."
                    : "There is. You have to take the Liber Vinculorum. As long as that Book sits in their room, none of us can rest.",
                true),
            new DialogueBeat(EleanorLabel, "Find the pages I hid around the house first. The rules they left in the foyer will get you killed if you trust them.", true),
            new DialogueBeat(EleanorLabel, "Go, Yelena, before I forget your voice too. Take whatever strength I have left.", true),
        };

        // ---------- Stealth rating (Story Bible; thresholds may change after playtests) ----------

        public static string Rating(int fullDetections, int sharedAlerts)
        {
            if (fullDetections == 0 && sharedAlerts == 0) return "Ghost";
            if (fullDetections <= 2 && sharedAlerts <= 1) return "Shadow";
            return "Noisy";
        }
    }
}
