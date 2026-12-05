using System.Runtime.CompilerServices;

// Setup code may change values the game only reads: the editor's asset builders and the tests that make their own guns,
// rounds and items. Nothing else can (CLAUDE.md, encapsulation).
[assembly: InternalsVisibleTo("PWTA.Game.Editor")]
[assembly: InternalsVisibleTo("PWTA.Game.Tests")]
