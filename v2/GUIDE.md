# How to work on this with your agents

This one is for you, not for the agents. It works the same way as the guide in your Diplomacy repo. Your agents get their rules from `AGENTS.md`. Most tools read that file by themselves. If yours doesn't, start every chat with "Read AGENTS.md and follow it".

## Who does what

| You | Your agents |
|---|---|
| Pick the next task | Find the cause, write the code and the tests |
| Play the game test with a second player | Build, run the checks, write the test steps for you |
| Decide when something goes public | Never publish by themselves |

An agent can't see the game. When it says something works, it has only read the code. **It works when you and a second player saw it.**

## What you need

- Your repo with this `v2` folder in it. Open your agents in the `v2` folder, because all paths in these guides start there.
- Bannerlord 1.5.7 and Improved Garrisons 4.3.1.0
- Coop 0.1.9 and the official dedicated server of the same version
- A PC that can run the server and the game, and a friend for the second player
- The .NET 8 SDK or newer and PowerShell 7

## The loop for every change

1. Give one task to one chat. Small tasks go well, big ones go wrong.
2. Let it write the change and a test, and ask to see the output of the checks.
3. Open a new chat and let it review the change. A fresh one finds more than the one that wrote it.
4. Play the test steps with two players, on the exact file you built. Any change after that means playing it again.
5. Keep the server's log and both players' logs, also when everything looked fine. Let an agent search them for `synchronization failed`, `synchronization stopped` and `Exception`.
6. Merge when it was played and the logs are clean.

Try things on a copy of your save.

## Your first game test

Set it up with the install steps in the README. Player 1's clan needs two towns or castles. Steps 5 and 6 need both players in one clan. If you can't get that, write them down as not tested.

Pick a recruitment limit you will recognise, such as 120. The slider only goes up to the size of the garrison.

| Step | Do this | You should see |
|---|---|---|
| 1 | Player 1 opens the garrison panel in a town and sets the recruitment limit to 120 | The server's log says `MaxRecruitThreshold=120` |
| 2 | Player 1 leaves the server and joins again | The panel still says 120 |
| 3 | Save, stop the server, start it and join | Still 120 |
| 4 | Player 1 copies the settings to the second fief, then resets the first one | The second fief says 120, the first one has the defaults |
| 5 | Both players open the same town. Player 1 changes the limit, player 2 the regional recruitment | Both changes stay and both players see them |
| 6 | Both players change the limit at the same moment | Both panels end on the same number |
| 7 | A player of another clan looks at that town | They can't change it |

## Prompts you can paste

**Your first day**

> Read AGENTS.md and HANDOVER.md in full. Then tell me in plain words what this mod does, what is left to do, and what you need from me. Don't change anything yet.

**First build**

> Build this and run every check from section 4 of the handover. Show me the last lines of each. List what you couldn't run and why. Then write me the steps to set up a dedicated server with it on Coop 0.1.9.

**First game**

> Here are the logs of the server and both players. Compare them with section 6 of the handover and quote the lines you find. If one is missing, find the cause in the code before you change anything.

**Move it to the Coop API**

> Read section 3 of the handover and the addon in v2/Addon of my Diplomacy repo. Tell me your plan in five lines first. Then replace only the network part with a real Coop addon. Keep the ledger, the rules, the messages' numbers and the save as they are, and keep all tests green.

**Next feature**

> Take the next open point from section 5 of the handover. Tell me your plan in five lines first. Then do it by the steps in AGENTS.md and end with the game test I have to play.

**A bug**

> This happened. I did (your clicks), player 1 saw (what), player 2 saw (what), I expected (what). The logs of the server and both players are attached. Find the cause and quote the log line and the code line. Fix it only after you wrote a test that fails because of it.

**Review in a new chat**

> Review the change on this branch against AGENTS.md. Look for things that only change one PC, checks the server doesn't make, patches that also run in single player, and claims nobody tested. Give me a list with file and line. Don't change anything.

## When to stop an agent

- It wants to rewrite a file that worked, for a small change
- It fixes the same bug for the third time. Start a new chat with the logs and let it find the cause again
- It switches off a test to get a green build
- It wants to copy code from Improved Garrisons, CoopModPatch or Coop
- It says it works and can't show you the output

## When you ask me

Mention me with @Coodsz on a PR when you want a review. Best is to add what you changed, what you played and with how many players, and the logs.
