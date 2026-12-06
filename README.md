# LogikUCeker

**C# / .NET 10 konzolni program koji sam izvlači rezervacije iz Logik ERP-a i šalje ih na [Čeker](https://github.com/cvijander/ceker), aplikaciju za proveru pakovanja na PDA skeneru.**

*A .NET 10 console app that drives the Logik ERP desktop UI (Win32 + FlaUI), exports reservations to PDF, detects real content changes (SHA-256 text fingerprint) and uploads them to a warehouse PDA checker. Logik has no API, so the program does what a person would do, safely and only when the PC is idle.*

Opis sa slikama: **[cvijander.com/ceker](https://cvijander.com/ceker)**

| | |
|---|---|
| Automatizacija | Win32 poruke + FlaUI (UI Automation): filter, pretraga, otvaranje rezervacije, izvoz u PDF |
| Izmene | PdfPig tekst → bez vremena štampe → SHA-256 otisak; isti otisak = „bez izmena” |
| Ne smeta korisniku | low-level hook za miš/tastaturu → auto-pauza; radi samo u radnom vremenu |
| Bezbednost | lozinka za Logik samo kroz Windows DPAPI; ključ i podešavanja nisu u repozitorijumu |
| Server | PHP API Čekera: verzije, zaključavanje, „srce” (PDA vidi da program radi), VP status |

> Podešavanja (`logik-u-ceker.json`), stanje i log se ne čuvaju u repozitorijumu.

---

## Uputstvo (Logik → Čeker)

Iz Logika sam izvozi MP rezervacije koje čekaju pakovanje i šalje ih na Čeker.

## Šta radi

1. U Logiku otvori **Dokumenti** (ako već nisu otvoreni: F5, a ako to ne uspe klik na „Dokumenti” levo; Ctrl+F5 bi otvorio Sigurnost) i **sam podesi filter** (`AutoFilter`): Od datuma = danas minus `DanaUnazad`, Do datuma = danas,
   Status = `Proknjižen`, pa za svaki Real. status posebno (`Spakovano Yandex`, `Tura 02`, pa `Neverifikovan` za VP) klikne **Pronađi**.
   Umesto 800+ redova obrađuje samo par desetina. Na kraju vrati Real. status na prazno.
2. Ide red po red: dvoklik → rezervacija.
3. Uzima samo **naše**: Real. status `Spakovano Yandex` (MP) ili `Tura 02` (Jakov; „Tura 2” i „Tura 02” su isto). Sve ostalo preskače.
   Ako je naša i **„Štampaj” aktivno**:
   Štampaj → U redu → Prikaz za štampu → Datoteka → Izvezi... → Save As (PDF) → `307966.pdf`.
4. PDF pošalje na Čeker i premesti u `C:\Ceker\Posalji\Poslato\<datum>\`.
5. Ako je „Štampaj” sivo (otknjižena = već obrađena, „kasa”) – preskače.
6. **Provera izmena:** za svaku poslatu rezervaciju pamti „otisak” teksta PDF-a (`Poslato\stanje.json`). Sledeći put izveze ponovo i uporedi:
   - isto → „bez izmena”, ništa ne šalje;
   - drugačije → šalje novu verziju na Čeker (žuto ⚠ + zvuk). Na PDA se tada vidi šta je dodato/izbačeno/promenjeno, a ako je rezervacija u radu – izmena čeka odobrenje.
   Uz `IntervalMinuta` (npr. 10) ovo radi samo, tokom dana.
7. Rezervaciju uvek zatvara sa **Otkaži**. Ništa ne knjiži i ne menja.

Kad dvoklik ne otvori rezervaciju, ili se isti broj ponovi, spisak je gotov.

Tasteri: **PAUSE** = pauza/nastavak, **SCROLL LOCK** = prekid.

## Rad tokom dana (ne smeta ti)

Program prati **samo tvoj** miš i tastaturu (svoje klikove prepoznaje i ne broji ih):
- prolaz kreće tek kad računar **miruje** `MirovanjeSekundi` (120 s). Prvi prolaz posle pokretanja kreće posle 10 s. Zadnjih 5 s pišti – dirni miš ako hoćeš da odložiš;
- ako dirneš miš ili tastaturu **dok radi** → **AUTO PAUZA** (kratak zvuk), čeka da opet miruje `NastaviPosleSekundi` (30 s), vrati Logik u prvi plan i nastavi;
- ako jedan prolaz pukne, javi grešku i proba opet u sledećem prolazu;
- naslov konzole pokazuje stanje: „čekam mirovanje (… s)”, „radi”, „sledeći u 10:40”.

Pusti ga ujutru sa `IntervalMinuta: 10` i zaboravi – radi dok si u magacinu.

## Podešavanja (`logik-u-ceker.json`, pravi se pri prvom pokretanju)

| polje | značenje |
|---|---|
| `Kljuc` | ključ za Čeker server (isti kao na PDA) |
| `Ime` | ko je poslao (vidi se u Čekeru) |
| `Folder` | `C:\Ceker\Posalji` |
| `PrviRedY` | piksela od vrha tabele do sredine prvog reda (35) |
| `VisinaReda` | razmak između redova (18) – ako preskače ili duplira redove, ovo se podešava |
| `NasiStatusi` | koji Real. statusi su naši (`Spakovano Yandex`, `Tura 2`) |
| `NasiDodaciUBroju` | dodatak u broju koji znači naše (prazno = ne koristi se) |
| `SaljiVeleprodaju` | true = šalje i veleprodaju (`VeleprodajaStatusi`, npr. `Neverifikovan`) kao `VP-broj.pdf` – u Čekeru narandžasto; false = ne šalje |
| `AutoFilter` | true = sam upisuje filter (preporučeno); false = koristi filter koji si ti ostavio |
| `DanaUnazad` | Od datuma = danas minus ovoliko (5) |
| `AutoDatum` | true = sam upisuje Od/Do datuma |
| `Status` | `Proknjižen` |
| `RedOdDatuma`, `RedDoDatuma`, `RedStatus`, `RedRealStatus` | redni broj reda u filteru, Tip = 0 (2, 3, 4, 17) – menja se samo ako Logik promeni filter |
| `VeleprodajaSvakiProlaz` | 1 = VP svaki prolaz; 3 = svaki treći |
| `RadnoVreme`, `RadnoVremeOd`, `RadnoVremeDo`, `RadniDani` | radi samo u radno vreme (09:00–15:00, pon–pet = 1–5); van toga čeka. `RadnoVreme: false` = uvek |
| `PokreniLogik`, `LogikPutanja`, `KorisnickoIme`, `LozinkaZasticena` | ako Logik nije upaljen – sam ga pokrene i prijavi se. Lozinku pita jednom i čuva je šifrovanu (Windows DPAPI) |
| `IntervalMinuta` | 0 = jedan prolaz; 10 = ponavlja na svakih 10 min |
| `MirovanjeSekundi` | koliko računar mora da miruje pre prolaza (120; 0 = ne čeka) |
| `AutoPauza` | true = staje kad dirneš miš/tastaturu dok radi |
| `NastaviPosleSekundi` | posle auto pauze nastavlja kad miruje ovoliko (30) |

`logik-u-ceker.json` sadrži ključ – ne kači ga na GitHub.

## Prvo testiranje

Podesi filter tako da ima 2–3 reda, pokreni i gledaj. U logu (`logik-u-ceker.log`) za svaki red piše
broj rezervacije – ako se neki red preskoči ili otvori dvaput, podesi `VisinaReda`.

## Novo (06.12. 16:20)
- **Srce**: posle svakog prolaza javi Čekeru „živ sam, sledeći ~HH:MM“. Na PDA (v80) gore piše 🟢 / 🔴.
- **VpPreskociDodatke** `["licno","lično"]` – VP rezervacije kojima u komentaru piše „Lično“ se ne šalju.
- **Log** `logik-u-ceker.log` čuva samo poslednjih 14 dana.

## Da se sam pali kad upališ računar
1. Win+R → `shell:startup` → Enter (otvori se folder Startup).
2. Desni klik na `LogikUCeker.exe` → *Pokaži više opcija* → *Kopiraj*… pa u Startup folderu desni klik → *Nalepi prečicu*.
3. Sutra kad upališ PC, sam se otvori i čeka radno vreme (RadnoVremeOd).

## VP Verifikovan (06.12. 16:45)
- `VpVerifikovanDanas` (true) i `VpVerifikovanStatus` ("Verifikovan"): posle Neverifikovan prođe još i Verifikovan, ali samo od današnjeg datuma (ponedeljkom od petka). Tako se prate izmene i kad kolege već pakuju.
- U Čekeru (v81) na uređaju kolege: Početna → **Uloga** → Veleprodaja. Vidi i radi samo VP.

## VP status → Čeker (06.12. 17:30)
- Posle prolaza šalje Čekeru Real. status svake VP rezervacije (Neverifikovan / Verifikovan).
- Ako je ceo Neverifikovan spisak pregledan, VP koje više nisu Neverifikovan server označi kao Verifikovan (spakovane).
- Čeker v83: Verifikovane VP idu u posebnu sekciju „✅ Verifikovano u Logiku — već spakovano“, skener ih ne otvara.
- `[PAŽNJA] Kraj vidljivog dela tabele` = ima više redova nego što staje na ekran → uvećaj prozor Logika.
