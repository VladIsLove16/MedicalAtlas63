using System.Runtime.CompilerServices;

// TCP transport is deliberately internal to the atlas. EditMode tests may
// exercise its real socket behavior without making it part of a public API.
[assembly: InternalsVisibleTo("Atlas.RemoteControl.EditModeTests")]
