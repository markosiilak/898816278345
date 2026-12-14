# Alexela andmetekompass — selgituskiri

> [!NOTE]
> Selgituskiri annab ülevaate sellest, kelle probleemi rakendus lahendab, millistel andmetel see põhineb,
> mida andmed näitavad, kuidas masinõppe tulemusi hindasin, kui kaua töö kestis ja mida teeksin järgmisena.
>
> Rakenduse link ja ligipääs on kirjas [README](./README.md) jaotises „Submitting to the reviewers“.
>
> Arvud kajastavad seisu **14.12.2026**. Kontrollisin need üle kohaliku andmebaasi ja API vastuste põhjal
> (`/api/decomposition`, `/api/forecast`, `/api/demand-forecast`, `/api/sales`). Andmete uuenedes arvud muutuvad.

## Sisukord

1. [Kelle probleemi lahendasin](#1-kelle-probleemi-lahendasin)
2. [Kasutatud andmed](#2-kasutatud-andmed)
3. [Mida ma analüüsist järeldan](#3-mida-ma-analüüsist-järeldan)
4. [Masinõpe ja selle hindamine](#4-masinõpe-ja-selle-hindamine)
5. [Ajakulu](#5-ajakulu)
6. [Mida teeksin edasi](#6-mida-teeksin-edasi)
7. [AI-tööriistad](#7-ai-tööriistad)

## Kokkuvõte

- **Diisli hinnast (1,955 €/l) moodustab tootehind 41,9%, aktsiis ja käibemaks kokku 41,3% ning jääkvahe 16,9%**
  (0,330 €/l). Jääkvahe hõlmab logistikat, jaemüüki ja kasumit ning seda tasub jälgida sama hoolega kui tootehinda
  ([jaotis 3](#3-mida-ma-analüüsist-järeldan)).
- **Mudel ei ole naiivsest prognoosist usaldusväärselt parem.** Seetõttu kasutatakse praegu kõigi toodete
  hinnaprognoosis naiivset võrdlusalust („hind jääb samaks“): mudel võitis diisli ja bensiini 95 puhul vaid ühes
  kuuest aknast ning kütteõli puhul mitte üheski ([jaotis 4](#4-masinõpe-ja-selle-hindamine)).
- **Ka nõudluse prognoos põhineb praegu võrdlusalusel** („sama palju kui mullu“) ja sisaldab 80% prognoosivahemikku.
- **Tööle kulus 13 tundi.** AI abil valmisid testid ja dokumentatsioon ning tehti kontrollid
  ([jaotis 5](#5-ajakulu) ja [jaotis 7](#7-ai-tööriistad)).

## 1. Kelle probleemi lahendasin

**Rakenduse kasutaja on Alexela töötaja** — näiteks jaemüügi hinnastaja või võrgu juht. Tavalisel nädalal
muutub pumbahind keskmiselt 5 senti, mistõttu on hinnastajal vaja muutusi tähelepanelikult jälgida
(vt [jaotis 3](#3-mida-ma-analüüsist-järeldan)).

Hinnastaja peab teadma:

> **Kui suure osa tanklahinnast moodustavad sisendkulu ja maksud, kui suur on jääkvahe ning kas järgmisel nädalal
> võib hind tõusta või langeda?**

Rakendus ei ole mõeldud tankla kliendile.

> [!IMPORTANT]
> **Piirang.** Ettevõtete ega tanklate müügi- ja marginaaliandmed ei ole avalikud; avalik on ainult kogu turu müük
> liitrites. Seepärast ei modelleeri ma Alexela kasumit, vaid arvutan avalikest andmetest **jääkvahe**
> (inglise keeles _spread_): pumbahinna osa, mis jääb alles pärast tootehinna, aktsiisi ja käibemaksu mahaarvamist.
> See katab logistika- ja jaemüügikulud ning kasumi. Ma ei nimeta seda marginaaliks, sest nii võiks kasum tegelikust
> suuremana paista.

## 2. Kasutatud andmed

| Andmestik                                                              | Allikas                                                | Sagedus                   | Kirjeid andmebaasis (14.12.2026)           |
| ---------------------------------------------------------------------- | ------------------------------------------------------ | ------------------------- | ------------------------------------------ |
| Eesti jaemüügihind (95, diisel, kütteõli, LPG), aktsiisi ja KM ajalugu | EU Weekly Oil Bulletin (XLSX)                          | kord nädalas / muutumisel | 4 381 (kõik tooted, alates 2005)           |
| Rafineeritud toodete hinnad (RBOB `RB=F`, kütteõli `HO=F`, USD/gal)    | Yahoo Finance chart API (JSON)                         | iga päev                  | 20 130 (diisel ja kütteõli mõlemad `HO=F`) |
| Brenti toorõli (USD/bbl)                                               | FRED `DCOILBRENTEU` peegel (CSV)                       | iga päev                  | 9 147                                      |
| EUR/USD kurss                                                          | ECB andmeportaal (CSV)                                 | iga päev                  | 4 340                                      |
| Diislikütuse tarned Eesti siseturule (nõudlus)                         | Eurostat `nrg_cb_oilm`, `GID_OBS`/`O4671`              | kuu, 01.2008–08.2026      | 222                                        |
| Tanklate jaemüük liitrites (95, 98, diisel; Eesti ja maakonnad)        | Maksu- ja Tolliamet, „Kütuse müügi koondandmed“ (XLSX) | kuu, 02.2019–11.2026      | 3 102 (282 riigi ja 2 820 maakonna rida)   |
| Eesti päevane elektrihind (Nord Pool spot, 15 min, EUR/MWh)            | Elering NPS API (JSON, võtmeta)                        | iga päev (15 min samm)    | vt `/api/health` (`electricityPrices`)     |

### Kolm valikut, mis tulemust mõjutasid

1. **Bülletäänil puudub API** (saadaval on ainult HTML ja XLSX). Seepärast võtan pumbahinna bülletäänist ja
   rafineeritud toote hinna JSON API-st.
2. **Arvestan rafineeritud toote, mitte toornafta hinnaga.** Brenti kasutamine suurendaks jääkvahet rafineerimiskulu
   võrra. Brenti kasutan ainult siis, kui sobiv toote noteering puudub (LPG).
3. **Bensiin 98 jäi hinnaanalüüsist ja hinnaprognoosist välja.** Bülletäänis pole 98 veergu ning 98 pumbahinna
   kohta puudub avalik allikas. Ilma pumbahinnata ei saa hinda komponentideks jagada ega prognoosida. Ka nõudluse
   mudel vajab toote pumbahinna aastast muutust, mistõttu prognoosin nõudlust ainult bensiini 95 ja diisli puhul.
   Bensiini 98 **müük** on Maksu- ja Tolliameti andmetes siiski olemas ning kajastub nõudluse vaates. Koodis on
   `Euro98` väärtus reserveeritud, et andmebaasi vanad kirjed säilitaksid oma tähenduse.

### Elektri vaade

Elektri vaade (`/electricity`) on eraldi. Seal näeb Eleringi börsihinna kuu keskmisi ja Alexela pakettide hindu,
mille olen käsitsi sisestanud (`src/data/electricity.ts`). Prognoosimudelis neid andmeid ei kasutata.

## 3. Mida ma analüüsist järeldan

### Hinna jaotus

07.12.2026 lõppenud nädalal oli diisli hind **1,955 €/l**:

| Komponent                                  |       €/l |   Osakaal |
| ------------------------------------------ | --------: | --------: |
| Tootehind (NYMEX kütteõli)                 |     0,818 |     41,9% |
| Aktsiis                                    |     0,428 |     21,9% |
| Käibemaks (24%, hinna sees)                |     0,378 |     19,4% |
| **Jääkvahe** (logistika + jaemüük + kasum) | **0,330** | **16,9%** |

Bensiini 95 puhul olid tootehind 0,593 €/l, aktsiis 0,591 €/l ja käibemaks 0,326 €/l — kokku **89,7%**
hinnast. Jääkvahe oli 0,173 €/l (10,3%).

### Järeldused

1. **Ainult tootehinna jälgimisega jääb pool pilti nägemata.** 54 nädala jooksul (01.12.2025–07.12.2026)
   oli diisli jääkvahe **0,037–0,365 €/l** (mediaan 0,168). Nädalaga muutus see keskmiselt 5,1 senti, samal ajal
   kui tootehind muutus 4,6 senti. Seetõttu tasub jääkvahet jälgida sama hoolega kui tootehinda.
2. **Maksumuudatused võivad hinda järsult muuta**, sõltumata turuolukorrast (käibemaks tõusis 22%-lt 24%-le
   01.07.2025). Seetõttu käsitlen aktsiisi ja käibemaksu muutusi mudelis eraldi astmeliste muutustena.
3. **Riike saaks võrrelda**, et näha, kas hinnavahe tuleneb maksudest või jääkvahest. ELi keskmist rida pole ma
   aga veel kontrollinud ega andmebaasi laadinud.

### Nõudlus

Kogu Eesti turg, detsember 2025 – november 2026:

- Võrreldes eelmise 12 kuuga müüdi **283,1 mln l bensiini (+2,4%)** ja **759,1 mln l diislit (+0,4%)**.
  Bensiin 98 moodustab 37,4% bensiinimüügist.
- 2026. aasta septembrist novembrini müüdi diislit **4,4% vähem** (198,3 → 189,5 mln l), samal ajal kui keskmine
        pumbahind oli **53% kõrgem** (1,345 → 2,062 €/l). Bensiini müük vähenes 2,2% (44,5 → 43,5 mln l) ja bensiini 95
        hind tõusis 26% (1,468 → 1,850 €/l). See on tähelepanek, mitte hinnatundlikkuse hinnang: ma ei arvestanud
        piirikaubanduse, majanduse olukorra ega ilmastikuga.
- Maakonnad liiguvad eri suunas: diisel kasvas Raplamaal 12,2% ja Pärnumaal 5,9%, Ida-Virumaal langes 5,0%.

## 4. Masinõpe ja selle hindamine

### Ülesanne

Prognoosida järgmise nädala jaemüügihinda ning anda hinnastajale üks kahest signaalist: „hinnalangus tõenäoline“
või „langust ei prognoosita“.

### Mudel

Kasutan ML.NETi **FastTree** mudelit (gradientvõimendatud otsustuspuud), mis prognoosib **hinna nädalast muutust**,
mitte hinnataset. Valisin selle lähenemise järgmistel põhjustel:

- Andmeid on vähe (~700 nädalarida toote kohta) ja need on tabelikujul, kus puumudel on tavaliselt hea valik.
- Kütusehinna liikumine sarnaneb peaaegu juhusliku käiguga: hinnataset ennustav mudel kordaks sisuliselt eelmise
  nädala hinda. Nädalast muutust ennustades saab mudel arvesse võtta näiteks tootehinna muutust või uut maksumäära.
  Katses jäi hinnataset ennustav mudel naiivsele prognoosile alla (diisli MAPE 3,37% vs 2,94%), muutust ennustav
  mudel aga edestas seda (2,74% vs 2,94%).
- **Kasutan ainult muutust kirjeldavaid tunnuseid:** pumbahinna muutused viimase nelja nädala jooksul, tootehinna
  muutus sel ja eelmisel nädalal ning aktsiisi ja käibemaksu muutused. Hinnataset kirjeldavad tunnused jätsin välja,
  sest mudel õppis nende põhjal reegli „kõrge hind hakkab langema“. See ei pea eri aastatel paika: 2022. ja 2026.
  aastal tõusis hind kõrge hinnataseme juurest veelgi, 2025. aastal aga langes.

### Hindamine

**Tagasivaatetest (walk-forward backtest)** hõlmab viimast 52 nädalat: iga nädala mudelit treenin ainult selleks
hetkeks olemas olnud andmetel. Hindan keskmist absoluutviga (MAE) ja keskmist absoluutset protsentuaalset viga (MAPE) ning
võrdlen tulemusi naiivse prognoosiga („hind jääb samaks“). 80% prognoosivahemiku arvutan tagasivaatetesti vigade 10. ja 90. protsentiili põhjal; normaaljaotust ma ei eelda.

### Tulemused

Seisuga 07.12.2026, viimase 52 nädala põhjal; API `/api/forecast`:

| Toode      | Mudeli MAE, €/l | Mudeli MAPE | Naiivne MAE, €/l | Naiivne MAPE | Kasutusel   |
| ---------- | --------------: | ----------: | ---------------: | -----------: | ----------- |
| Diisel     |          0,0432 |       2,39% |           0,0538 |        2,94% | **naiivne** |
| Bensiin 95 |          0,0307 |       1,79% |           0,0359 |        2,09% | **naiivne** |
| Kütteõli   |          0,0523 |       3,83% |           0,0437 |        3,15% | **naiivne** |

Miks kasutatakse kõigi toodete puhul naiivset prognoosi:

- **Diisel:** mudel võitis viimases aknas, kuid kuuest aknast kokku ainult ühe. Nõutud on vähemalt neli võitu.
- **Bensiin 95:** mudel võitis viimases aknas, kuid kuuest aknast kokku ainult ühe.
- **Kütteõli:** mudel kaotas ka viimases aknas ega võitnud üheski kuuest aknast.

> [!IMPORTANT]
> **Kõige olulisem järeldus: mudel ei ole naiivsest prognoosist usaldusväärselt parem.** Kordasin tagasivaatetesti
> kuues järjestikuses 52-nädalases aknas. Diisli ja bensiini 95 puhul võitis mudel ainult viimases aknas; kütteõli
> puhul ei võitnud ta üheski. Seega kehtivad tabeli paremad tulemused ainult viimase 52 nädala kohta.

Seepärast **kasutan mudelit ainult siis, kui see võidab viimases aknas ja vähemalt neljas aknas kuuest**;
vastasel juhul kasutan naiivset prognoosi. Praegu on naiivne prognoos kasutusel kõigi toodete puhul. API väljad
`metrics.model`, `metrics.windowsWon` ja `metrics.windows` näitavad, milline prognoos on kasutusel;
`metrics.mae` ja `metrics.mape` näitavad alati mudeli tulemust.

### Signaal „hinnalangus tõenäoline“

Tagastan API-s koodi `wait` ainult siis, kui kõik järgmised tingimused on täidetud:

1. prognoositud langus on suurem kui mudeli tavaline viga (MAE);
2. prognoositud langus ei ületa kolme veamarginaali;
3. ka 80% prognoosivahemiku ülemine piir on praegusest hinnast madalam;
4. varasemaid langussignaale on backtestis vähemalt 20 ja hind on pärast neid keskmiselt langenud.

Praegu on kõigi toodete puhul signaal „langust ei prognoosita“ (`rationaleCode: naive`).

### Ebakindlus

80% prognoosivahemik laieneb prognoosiperioodi pikkuse ruutjuurega. Diisli puhul on vahemik ühe nädala
prognoosis ±0,08 €/l ja 26 nädala prognoosis ±0,43 €/l ehk ligikaudu 5,1 korda laiem (√26 ≈ 5,1). Seetõttu ei tasu
pika perioodi prognoosi võtta ühe kindla hinnanumbrina.

**Piirang:** eeldan, et tootehind, aktsiis ja käibemaks jäävad praegusele tasemele; naftaturu liikumist ma ei prognoosi.

### Nõudluse prognoos

Riigi kuine bensiini 95 ja diisli müük ajavahemikul 02.2019–11.2026 (94 kuud). Prognoos näitab muutust võrreldes
eelmise aasta sama kuuga. Võrdlusalus on „sama palju kui mullu“. Kasutan mudelit ainult siis, kui see võidab viimases
12 kuu aknas ja vähemalt kahes aknas kolmest.

| Toode  | Mudeli viga viimases aknas | Võrdlusaluse viga | Kasutusel   |
| ------ | -------------------------: | ----------------: | ----------- |
| Diisel |                      4,33% |             4,30% | võrdlusalus |
| Euro95 |                      7,02% |             4,11% | võrdlusalus |

Euro95 mudel ei võitnud üheski aknas. Mõlema toote puhul kasutan võrdlusalust, seega tähendab prognoos sisuliselt
„sama mis mullu“ koos 80% prognoosivahemikuga. Parema mudeli loomiseks oleks vaja pikemat ajalugu või lisasignaale,
näiteks Läti hindu või turismiandmeid.

### Küsimused mudelite kohta

Leht `/ml` vastab töötaja küsimustele (näiteks „Miks on diisli prognoos võrdlusalus?“), tuginedes reeglitele ja
samadele tagasivaatetesti tulemustele. Soovitusnupud annavad vastuse alati reeglite põhjal.

Kui serveris on API-võti seadistatud, saadab rakendus küsimuse Google Gemini mudelile:

- Gemini **ei saa andmebaasi ega SQL-i**: ta võib kutsuda ainult kirjutuskaitstud funktsioone (hinnad, müük,
  maakonnad, prognoosid, elektri hind, andmete värskus).
- Google'ile saadetakse **küsimus ja funktsioonide tagastatud andmed**.
- Tagasisidet ja kommentaare ei saadeta.
- Kui võtit pole või tekib tõrge, vastavad märksõnareeglid. Kui need küsimusele vastust ei leia, annab rakendus sellest kasutajale teada.

#### Näide `/ml` vastusest (Gemini, 16.12.2026)

**Küsimus:** „Kui palju maksis diisel pool aastat tagasi?“

Gemini kutsus funktsiooni `get_price_history` (diisel, 26 nädalat). See loeb kohalikust andmebaasist samu
hinnakomponente, mida kasutab `/api/decomposition`.

**Vastus:** 15.06.2026 nädalal maksis diisel **1,705 €/l**. Hind jagunes nii:

| Komponent |    €/l |
| --------- | -----: |
| Tootehind | 0,7434 |
| Aktsiis   |  0,428 |
| Käibemaks |   0,33 |
| Jääkvahe  | 0,2036 |

Arvud kattuvad täpselt `/api/decomposition` vastusega ja summa klapib:
(0,7434 + 0,428 + 0,2036) × 1,24 = 1,705. Google'ile saadeti küsimus ja funktsiooni tulemus, kuid andmebaasi
ennast Google ei näinud.

## 5. Ajakulu

Tööle kulus hinnanguliselt **13 tundi**. Ma ei pidanud ajalogi, vaid jaotasin aja etappide vahel tagantjärele,
lähtudes tavapärasest arendustööst. Üldjuhul võtavad andmeallikate, parserite ja testidega tegelemine rohkem aega
kui dokumentatsioon ja ülevaatus.

| Etapp                                                               | Tunde (hinnang) |
| ------------------------------------------------------------------- | --------------: |
| Probleemi püstitus ja andmeallikate kontroll                        |             0,5 |
| Andmete laadimine: parserid, korduskäivituse ohutus, auditijälg     |             3,0 |
| Hinna komponentideks jagamine, API ja testid                        |             1,5 |
| React/Mantine kasutajaliides                                        |             3,0 |
| Masinõpe: tunnused, backtest, mudeli valiku reegel, testid          |             3,3 |
| Dokumentatsioon ja paigaldusjuhend                                  |             0,1 |
| Nõudluse prognoos ja maakonnakaart                                  |             1,0 |
| Kujunduse tokenid ja liidese ühtlustamine                           |             0,5 |
| Projekti ülevaatus, andmete kontroll ja dokumentatsiooni parandused |             0,1 |
| **Kokku**                                                           |          **13** |

## 6. Mida teeksin edasi

1. **Lisaksin mudelisse Alexela kassaandmed ja tanklate asukohad**, et prognoosida nõudlust tanklate kaupa.
2. **Koguksin konkurentide päevahindu** (Olerex, Circle K, Terminal). Praegu on kasutatavad hinnad nädalased ja
   riiklikud.
3. **Täiendaksin nõudlusmudelit** Läti hinna ja majandusnäitajatega ning hindaksin hinna mõju müügile.
4. **Jälgiksin prognoosi kvaliteeti ajas** ja teavitaksin hinnastajat, kui see halveneb või signaal muutub.
   Teavituse saab ehitada `GET /api/recommendation` peale.
5. **Laadiksin bülletäänist EL-i keskmise**, et riikide võrdlus tekiks automaatselt.

## 7. AI-tööriistad

> [!IMPORTANT]
> **AI kirjutas kõik testid ja dokumentatsiooni ning tegi kõik kontrollid.** Nende hulka kuuluvad xUnit- ja
> Vitesti testid, brauseri suitsutest (`e2e`), projekti README, see selgituskiri ja `AGENTS.md`. AI tegi ka
> kontrollkäigud: kontrollis andmeallikaid päringutega, katsetas parsereid näidisfailidega, võrdles arve API vastustega
> ja kontrollis rakendust brauseris.

Hinnakomponentide summa on testidega tagatud. Mudeli sihtmärgi (hinnamuutuse) valisin mõõdetud tulemuste põhjal.
Seega kirjeldab [jaotise 5](#5-ajakulu) ajakulu AI abil tehtud tööd, mitte seda, kui kaua võtaks sama töö tegemine
ilma AI-ta.
