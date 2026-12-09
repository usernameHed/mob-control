using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace UnityEssentials.Claude
{
    /// <summary>
    /// Setting a project up for Claude, or bringing that setup up to date: the files Claude Code reads at the start of every
    /// session (CLAUDE.md and four under _Claude/), and Unity's own tools for coding agents (ProjectTools). Two steps, so nothing is written unseen: Claude reads the project and
    /// proposes every file in the chat, and the person presses Apply. A project can opt out with a file
    /// <c>.claude-no-setup</c> at the repository root (this task's own repository does: its files are the submission).
    /// </summary>
    public static class ProjectSetup
    {
        public const string OPT_OUT_FILE = ".claude-no-setup";
        // what the chat shows as the question; the instructions travel in the editor-state field, which the chat does not show
        public const string PROPOSE_NEW = "Set up this project for Claude";
        public const string PROPOSE_UPDATE = "Update this project's Claude setup";
        public const string APPLY = "Apply the setup";
        public const string MARKER = "[PROJECT SETUP]";
        public const string APPLY_MARKER = "[PROJECT SETUP APPLY]";

        public static readonly string[] Files = { "CLAUDE.md", "_Claude/AGENT_CEO.md", "_Claude/AGENT_CTO.md", "_Claude/SESSION_LOG.md" };

        public static string Root { get { return (GuestClaude.WorkingFolder()); } }

        /// <summary>Whether the chat offers the setup here: not in a repository that opted out</summary>
        public static bool Offered { get { return (!File.Exists(Path.Combine(Root, OPT_OUT_FILE))); } }

        public static List<string> Missing()
        {
            return (Files.Where(f => !File.Exists(Path.Combine(Root, f))).ToList());
        }

        /// <summary>The label of the button: setting up when nothing is there yet, updating when something is</summary>
        public static string Label()
        {
            return (Missing().Count == Files.Length ? PROPOSE_NEW : PROPOSE_UPDATE);
        }

        public static bool IsSetupInstruction(string editor)
        {
            return (!string.IsNullOrEmpty(editor) && editor.StartsWith("[PROJECT SETUP"));
        }

        public static bool IsProposal(string prompt)
        {
            return (prompt == PROPOSE_NEW || prompt == PROPOSE_UPDATE);
        }

        public static string ProposeInstructions()
        {
            List<string> missing = Missing();
            return (MARKER + "\nThe user asks you to set up this repository for Claude Code, or to update its setup. The files, at the repository root: "
                + "CLAUDE.md (the entry point: what the project is, the hard rules, quick commands, what to read before which task; it imports the three files below with @_Claude/AGENT_CEO.md, @_Claude/AGENT_CTO.md and @_Claude/SESSION_LOG.md), "
                + "_Claude/AGENT_CEO.md (the owner's view: goals, priorities, standing permissions, what is out of scope), "
                + "_Claude/AGENT_CTO.md (how it is built: stack, folders, rules, code style), "
                + "_Claude/SESSION_LOG.md (newest entry first, five lines at most each, a short \"Where things stand\" block on top).\n"
                + (missing.Count == 0 ? "All four exist now." : "Missing now: " + string.Join(", ", missing) + ".") + "\n"
                + "Among CLAUDE.md's hard rules, put this one: what is learnt by trial and error (a test that hung or failed, a wrong guess about the project, a fix the user had to ask for twice) is written down at once, "
                + "one short line in the _Claude file it belongs to, so the next session does not pay for it again.\n"
                + "First read the project: its README, folders, Packages/manifest.json, assembly definitions, scripts, scenes and any Claude files already there. "
                + "Then propose each file. For one that exists, keep what is still true and the owner's own rules, correct what is out of date, add what is missing. "
                + "Never invent a fact: write \"to confirm\" where you are not sure. Use the language the existing files use, else English. "
                + "Show every file in full in your answer. Write nothing yet: the user presses Apply when happy, and may ask for changes first.\n"
                + "Unity's own tools for coding agents, which this window adds itself when Apply is pressed (do not install them, do not list them as files): "
                + ProjectTools.Summary() + ". "
                + "In CLAUDE.md's quick commands, add a short part on driving Unity, naming only the tools installed or being added: "
                + "the Unity CLI `unity` (run in the Unity project folder \"" + ProjectTools.ProjectFromRoot + "\" or with --project-path): "
                + "`unity recompile` (compile check, prints the errors), `unity test` (EditMode/PlayMode tests), `unity build`, `unity status` (the open editors), "
                + "`unity command` (the open editor's own commands: play, capture, console; needs the Pipeline package); "
                + "the MCP server " + ProjectTools.MCP_NAME + " in .mcp.json (the same from Claude's tools); Unity's skills for Claude Code. "
#if !UNITYESSENTIALS_CLAUDE_STORE
                + "Also name this chat window's request files in Library/UnityEssentials.Claude/ (refresh.request, tests.request, play.request...), which work without the CLI.");
#else
                + "Say there that these are the way to drive the editor (compile, tests, play, console): the CLI from the shell, the MCP server from Claude's tools.");
#endif
        }

        public static string ApplyInstructions()
        {
            return (APPLY_MARKER + "\nThe user pressed Apply: write the files exactly as you proposed in this conversation, with any change the user asked for since. "
                + "Write only CLAUDE.md and the files under _Claude/ (create the folder if needed), nothing else in the repository: the window adds Unity's tools itself. Unity's MCP server (" + ProjectTools.MCP_NAME + ") is turned off on purpose while the setup is written, so the files are all this step touches: "
                + "do not try it and do not report it as missing or failing; it is there for the next questions. Then say in two lines what was written.");
        }
    }
}
