<p align="center">
  <img src="docs/banner.png" alt="Viggo+ til Windows" width="800">
</p>

<h4 align="center">Viggo i proceslinjen på Windows. Dit skema, dine lektier og beskeder, uden at åbne hjemmesiden.</h4>

Det er Windows-udgaven af [Viggo+ til Mac](https://github.com/otto-BigO/viggo-plus) med samme panel, farver og skrift.

<p align="center">
  <img src="docs/screens/panel.png" alt="Panelet" width="340">
  &nbsp;&nbsp;
  <img src="docs/screens/panel-friend.png" alt="En vens dag" width="340">
</p>

## Installér

Hent `ViggoPlusApp-win-x64-Setup.exe` fra den nyeste [udgivelse](https://github.com/otto-BigO/viggo-plus-windows/releases/latest) og kør den. Har pc'en en ARM-processor (fx Surface Pro X eller Snapdragon), så tag `win-arm64` i stedet.

Viggo+ installeres for din bruger og kræver ikke administrator. Første gang logger du ind på Viggo i et vindue i appen. Skriver du dit SkoleIT-login under Konto, logger appen selv ind igen, når Viggo logger dig ud. Koden gemmes krypteret med Windows, så kun din bruger kan læse den.

Windows SmartScreen kan advare, fordi appen ikke er signeret. Klik **Flere oplysninger** og **Kør alligevel**.

## Hvad den kan

- **Ikonet** i proceslinjen viser minutter til timen slutter eller starter.
- **Panelet** (klik på ikonet eller tryk Alt+V) viser hvad du har nu, resten af dagen, fødselsdage, middag, lektier og i morgen.
- **Venner**: tilføj venner fra Viggo under Indstillinger og se hvad de har nu, deres dag og hvornår I har fri samtidig. Det kræver ikke deres login.
- **Uge** viser hele ugen. Klik på en time for at se hvad læreren har skrevet.
- **Notifikationer** før timer, om nye beskeder og om lektier.
- **Opdateringer** hentes fra GitHub og installeres, når pc'en ikke er brugt i 5 minutter. Det kan slås fra under Generelt.

## Uge-overblik

Hele ugen med timer, middag, pauser og dine egne punkter. Klik på en time for at se hvad læreren har skrevet: hvad I skal, hvad du skal have med, og links til videoer og filer.

<p align="center">
  <img src="docs/screens/week.png" alt="Uge-overblik" width="800">
</p>

<p align="center">
  <img src="docs/screens/lesson.png" alt="Info fra læreren" width="360">
</p>

## Indstillinger

Klik på en side for at se den.

<details>
<summary><b>Generelt</b>: Start med Windows, opdateringer og genvejstast.</summary>
<br>
<p align="center"><img src="docs/screens/settings-generelt.png" alt="Generelt" width="680"></p>
</details>

<details>
<summary><b>Panel</b>: Hvad panelet viser.</summary>
<br>
<p align="center"><img src="docs/screens/settings-panel.png" alt="Panel" width="680"></p>
</details>

<details>
<summary><b>Ikonet</b>: Hvad ikonet i proceslinjen tæller ned til.</summary>
<br>
<p align="center"><img src="docs/screens/settings-ikonet.png" alt="Ikonet" width="680"></p>
</details>

<details>
<summary><b>Timer</b>: Egne navne og farver til timerne.</summary>
<br>
<p align="center"><img src="docs/screens/settings-timer.png" alt="Timer" width="680"></p>
</details>

<details>
<summary><b>Egne punkter</b>: Dine egne punkter i skemaet, fx træning.</summary>
<br>
<p align="center"><img src="docs/screens/settings-egne.png" alt="Egne punkter" width="680"></p>
</details>

<details>
<summary><b>Venner</b>: Tilføj og fjern venner.</summary>
<br>
<p align="center"><img src="docs/screens/settings-venner.png" alt="Venner" width="680"></p>
</details>

<details>
<summary><b>Notifikationer</b>: Hvad Viggo+ giver besked om.</summary>
<br>
<p align="center"><img src="docs/screens/settings-notifikationer.png" alt="Notifikationer" width="680"></p>
</details>

Billederne er lavet med opdigtede data (`scripts/screens.ps1`).

## Byg selv

Kræver .NET 10 SDK. Appen kan bygges på Windows, macOS og Linux.

```bash
dotnet test tests/ViggoPlus.Tests
dotnet publish src/ViggoPlus.Windows -c Release -r win-x64 -o publish/win-x64
```

`scripts/release.sh` bygger begge arkitekturer og laver installerne med [Velopack](https://velopack.io) (`dotnet tool install -g vpk`).

## Data

Indstillinger, venner og login ligger i `%APPDATA%\ViggoPlus`, og cache og log i `%LOCALAPPDATA%\ViggoPlus`. Appen taler kun med din skoles Viggo, Viggos billedserver og GitHub.

Viggo+ er ikke tilknyttet Viggo eller KOMiT.
