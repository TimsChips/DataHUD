# Security

## Report a Security Problem

Please don't post it as a normal issue, because everyone can read those. [Report it privately](https://github.com/TimsChips/DataHUD/security/advisories/new) instead. You need a GitHub account, and only the maintainer sees the report.

Say what happens, how to make it happen, and which version you have. DataHUD is a hobby project by one person, so an answer can take a few days.

Only the [latest version](https://github.com/TimsChips/DataHUD/releases/latest) gets fixes.

## Good to Know

- Download DataHUD only from this GitHub page.
- DataHUD isn't signed, so Windows may show an unknown publisher.
- DataHUD runs without administrator rights. Windows asks for permission only when you choose to install, update or remove DataHUD Sensors, or to install, set up or restart HWiNFO64.
- An update installs only when you choose Update, and only if the file is signed with the maker's own key and matches its SHA-256. The key is not on GitHub, so someone who took over this account couldn't make DataHUD accept an update of theirs. A first download by hand isn't checked this way, and versions before 1.0.6 only check the SHA-256.
- DataHUD Sensors is the only part with more rights. It is a Windows service, because reading the processor needs them. It only reads, hands out numbers through memory that other programs can only read, takes no commands, has no network code, and runs only while DataHUD does. Its download is signed with the same key as updates.
- It uses [PawnIO](https://github.com/namazso/PawnIO), a driver signed by Microsoft that runs only modules signed by its maker, and Intel's [PresentMon](https://github.com/GameTechDev/PresentMon). Both are unchanged and checked by fingerprint. Report problems in them to their makers.
- Sharing results is off until someone says yes. Then DataHUD sends one small report a day over HTTPS, doesn't follow redirects and ignores what the answer says. The code is `src/Share.cs`; what a report can hold is listed in the README.
- HWiNFO64 is a separate program and optional. Report problems in it to [its maker](https://www.hwinfo.com/).
