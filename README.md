# ArcaneMP Crash Olvasó

Windowsos program, amely kiolvassa az ArcaneMP (Hogwarts Legacy) crashek hibaüzeneteit, és magyarul elmagyarázza a gyakoriakat.

Indításkor magától megnyitja ezt a mappát:

```
%LOCALAPPDATA%\Hogwarts Legacy\ArcaneMP\Saved\Crashes
```

## Mit mutat

- egyszerű szavakkal, hogy mi a probléma, és mit érdemes kipróbálni
- az eredeti hibaüzenet
- hibakód, és ha megállapítható, a fájl, amelyben a hiba történt (a `.dmp` fájlból)
- futásidő, szabad memória, videókártya, driver, ArcaneMP-verzió, aktív modok azonosítói
- hívási lánc

A **Másolás** gomb a kijelölt crasht a vágólapra teszi, az **Összes mentése...** az összeset egy szövegfájlba írja.

## Adatvédelem

A crash fájlokban Epic-azonosító, felhasználónév és bejelentkezési kód is van. A program ezeket nem jeleníti meg, és nem is másolja ki. A program nem használ hálózatot. **Magát a crash mappát ne oszd meg nyilvánosan.**

## Fordítás

.NET SDK 8 vagy újabb kell hozzá:

```
dotnet build -c Release
```

Az elkészült `ArcaneCrashOlvaso.exe` a `bin\Release\net48` mappába kerül. A futtatáshoz a Windows 10/11 beépített .NET Framework 4.8-as verziója elég.
