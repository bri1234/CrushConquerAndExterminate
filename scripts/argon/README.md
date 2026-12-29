# Argon strategy trials

Run from the repository root. Give every build and tick limit a fresh output directory. Completed files in that directory are reused after an interruption. The last required argument sets the worker count. Optional arguments set the tick limit and a single zero-based case number.

```powershell
dotnet run -c Release --project scripts/argon -- artifacts/argon/reference dev 1 6
dotnet run -c Release --project scripts/argon -- artifacts/argon/reference reserve 2 6
dotnet run -c Release --project scripts/argon -- artifacts/argon/reference reserve 3 6
dotnet run -c Release --project scripts/argon -- artifacts/argon/reference normal 4 6
```

[Fixtures and starts](Program.cs) · [Measurements](MatchTrace.cs)

Case numbers are map index times six, plus faction pairing times two, plus start swap. Player 1 is balanced Argon. Player 2 is Helium. Compare identical map hashes, starts, seeds, costs and tick limits. Each JSON retains the outcome, final hash and both players' samples. An undecided match stays in the denominator. The normal subset uses both starts for one pairing per map with line of sight.

Time is in seconds except for fields named in ticks. Player index 0 in the samples is Argon. The first sampled mobile firing animation or cooldown approximates first contact. The first tanker unload starts the supply clock. A 90-second gap without another unload signals a possible interruption, including depletion. Neither diagnostic is a claim about the cause. Idle time is cumulative operational factory-seconds without active orders. Spending is net of refunds. Army value uses the catalog price of armed mobile units. A match ending before a checkpoint has no sample there.
