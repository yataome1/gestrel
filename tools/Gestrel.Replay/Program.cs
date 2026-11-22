using Gestrel.Replay;

return args.Length == 0 ? Usage() : args[0] switch
{
    "validate" => Commands.Validate(args[1..]),
    "replay" => Commands.Replay(args[1..]),
    "corpus" when args.Length > 1 && args[1] == "generate" => Corpus.Generate(args[2..]),
    "eval" => Corpus.Evaluate(args[1..]),
    "trace" => Trace.Run(args[1..]),
    "export-builtins" => Commands.ExportBuiltIns(args[1..]),
    _ => Usage(),
};

static int Usage()
{
    Console.WriteLine("""
        gestrel-replay — offline tools for Gestrel (CI and bug reproduction)

          validate <config.json>                    Parse, migrate and validate a configuration (FR-40)
          replay <events.jsonl> [--config <file>]   Replay a recorded hook event stream through the state
                                                    machine and engine; lines with "expect" are asserted
          corpus generate <dir> [--seed N] [--per-gesture N] [--negatives N]
                                                    Write a SYNTHETIC corpus (see tests/corpus/README.md)
          eval <corpusDir> [--config <file>] [--min-accept 0.97] [--max-false 0.01]
                                                    FR-11 acceptance / false-trigger rates, FR-13 conflicts
          trace --specs <dir> --tests <dir> [--out <file.md>]
                                                    Requirement ↔ test matrix; fails on uncovered auto requirements
          export-builtins <file.json>               Write the built-in gesture set (FR-15)
        """);
    return 2;
}
