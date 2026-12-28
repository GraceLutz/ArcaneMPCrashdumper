# ArcaneMP Crash Olvasó

Windowsos program, amely kiolvassa az ArcaneMP (Hogwarts Legacy) crashek hibaüzeneteit, és magyarul elmagyarázza a gyakoriakat.

Indításkor magától megnyitja ezt a mappát:

```
%LOCALAPPDATA%\Hogwarts Legacy\ArcaneMP\Saved\Crashes
```

## Más crashek megnyitása

A **ZIP vagy RAR megnyitása...** és a **Másik mappa...** gombbal nyithatod meg, vagy behúzhatod az ablakba. Egyszerre több archívum is megnyitható, és az is jó, ha a ZIP vagy RAR további ZIP és RAR fájlokat tartalmaz. A jelszóval védett archívumot előbb ki kell csomagolni. A **Saját crashek** gomb visszavált a saját mappádra.

## Mit mutat

- egyszerű szavakkal, hogy mi a probléma, és mit érdemes kipróbálni
- az eredeti hibaüzenet
- hibakód, és ha megállapítható, a fájl, amelyben a hiba történt (a `.dmp` fájlból)
- futásidő, szabad memória, videókártya, driver, ArcaneMP-verzió, aktív modok azonosítói
- hívási lánc

A **Másolás** gomb a kijelölt crasht a vágólapra teszi, az **Összes mentése...** az összeset egy szövegfájlba írja.

## Adatvédelem

A crash fájlokban Epic-azonosító, felhasználónév és bejelentkezési kód is van. A program ezeket nem jeleníti meg, és nem is másolja ki. A program csak a frissítéshez használ hálózatot: lekéri a GitHubról a legújabb verziót, a crashekből semmit nem küld el. A ZIP és RAR fájlokat a memóriában olvassa, nem csomagolja ki őket a lemezre. **Magát a crash mappát ne oszd meg nyilvánosan.**

## Frissítés

Induláskor a program megnézi a [Releases](https://github.com/GraceLutz/ArcaneMPCrashdumper/releases) oldalt, és ha van újabb verzió, letölti és kicseréli magát. Az új verzió a következő indításkor fut.

Új verzió kiadása: a `.csproj` fájlban növeld a `Version` értékét, majd készíts egy kiadást `v1.2.3` alakú címkével (tag), és csatold hozzá az exe-t vagy egy ZIP-et, amelyben az exe van.

## Fordítás

.NET SDK 8 vagy újabb kell hozzá:

```
dotnet build -c Release
```

Az elkészült `ArcaneCrashOlvaso.exe` a `bin\Release\net48` mappába kerül. Egyetlen fájl, a használt könyvtárak benne vannak (lásd `THIRD-PARTY-NOTICES.txt`). A futtatáshoz a Windows 10/11 beépített .NET Framework 4.8-as verziója elég.
