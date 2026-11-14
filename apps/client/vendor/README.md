# Vendored packet parsing libraries

Copied unchanged (sources only) from `albion-companion/apps/client/vendor`. They decode
Albion Online's Photon traffic; the client only adds map-change handlers on top.

| Folder | Origin | Notes |
| --- | --- | --- |
| `Albion.Network` | [DocTi/albion-network](https://github.com/DocTi/albion-network) | Handler chain and Photon receiver |
| `PhotonPackageParser` | [0blu/PhotonPackageParser](https://github.com/0blu/PhotonPackageParser) (MIT) | Photon UDP framing and fragments |
| `Protocol16` | Photon Protocol18 deserializer | Message bodies |
| `AlbionDataAvalonia.Shared` | Albion Data Project client | `OperationCodes` / `EventCodes` enums |

Check each upstream license before redistributing builds.

## After a game patch

Albion renumbers operations and events from time to time. If map changes stop being
detected, update `AlbionDataAvalonia.Shared/OperationCodes.cs` (and `EventCodes.cs`)
from the latest Albion Data Project client. The scanner reads `OperationCodes.Join` and
`OperationCodes.ChangeCluster` from that enum, so no other code needs to change.
