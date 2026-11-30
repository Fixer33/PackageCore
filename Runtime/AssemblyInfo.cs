using System.Runtime.CompilerServices;

// The Netcode adapter (optional assembly) and the tests implement the internal network session interface
[assembly: InternalsVisibleTo("Fixer33.Core.Netcode")]
[assembly: InternalsVisibleTo("com.fixer33.core.Editor.Tests")]
