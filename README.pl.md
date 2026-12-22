# AzerothPocket V1.1 — Pomocnik do Azeroth Survivors

**Język / Language / 语言 / Idioma / 言語：**  
[English](README.md) · [简体中文](README.zh-CN.md) · [Português (BR)](README.pt-BR.md) · **Polski** · [日本語](README.ja.md)

> **Ważne — Zakres i ograniczenia:** **Tryb kooperacji NIE jest obsługiwany.** Aby nie wpływać na balans gry, narzędzie przeznaczone jest **wyłącznie do lokalnej gry jednoosobowej**: farmienia ekwipunku, testów zapisu i testów umiejętności. Nie używaj go w rozgrywkach kooperacyjnych ani w żadnym trybie współdzielonym z innymi graczami.

Mały (~170 KB), jednoplikowy pomocnik pamięci, który wystarczy uruchomić podwójnym kliknięciem. Robi tylko trzy rzeczy: **zmienia Złoto, Reroll i Wygnanie**.

---

## Gra i Wymagania

| Element | Szczegół |
| --- | --- |
| Gra | Azeroth Survivors (Aethus, `wow.aethus.pl`) |
| **Zweryfikowana wersja** | **v0.148.0 (Windows x64)** |
| System | Windows 10 / 11 x64 |
| Środowisko | **.NET Framework 4.8 (wbudowany w Windows)** — nie trzeba instalować .NET 10 ani innego runtime |
| Inne wersje gry | Nieprzetestowane; aktualizacja może zmienić offsety lub strukturę postaci |

---

## Funkcje

- **Złoto** — wpisanie dowolnej liczby całkowitej
- **Reroll** — wspólny dla umiejętności i ekwipunku
- **Wygnanie**
- **Uruchamianie jednym kliknięciem** — bez instalatora i dodatkowego runtime
- **Zawsze na wierzchu** — okno pozostaje nad grą w pełnym ekranie
- **Zlokalizuj ponownie** — ręczne przeskanowanie aktualnej postaci
- **Zapis jednego pola** — Enter w polu zapisuje tylko je
- **Zapis wszystkich trzech** — przycisk *Zastosuj*
- **Automatyczna relokalizacja** — po restarcie gry (zmiana PID) lub utracie adresu narzędzie samo lokalizuje postać i powtarza zapis
- **Weryfikacja odczytu** — po zapisie wartość jest odczytywana ponownie; wynik pojawia się tylko w pasku statusu, bez wyskakujących okien
- **5 języków** — English, 简体中文, Português (BR), Polski, 日本語; przełącznik w prawym górnym rogu, przy pierwszym uruchomieniu język systemowy (domyślnie angielski)

---

## Jak Używać

1. Uruchom grę i **wejdź do rozgrywki** (struktura postaci istnieje tylko w trakcie rozgrywki).
2. Uruchom `AzerothPocket.exe` podwójnym kliknięciem. W pełnym ekranie zaznacz *Zawsze na wierzchu*.
3. Poczekaj, aż pasek statusu zzielenieje: **„Znaleziono. Zmień wartości i zastosuj.”**
   - Jeśli widzisz „Lokalizowanie…”, poczekaj kilka sekund.
   - Jeśli widzisz „Nie znaleziono postaci…”, wejdź do rozgrywki i kliknij *Zlokalizuj ponownie*.
4. Wpisz wartości:
   - kliknij **Zastosuj**, aby zapisać wszystkie trzy pola, lub
   - naciśnij **Enter** w wybranym polu, aby zapisać tylko je.
5. Sprawdź pasek statusu: *„Zastosowano wszystkie trzy”* oznacza sukces. Jeśli odczyt się nie zgadza, patrz niżej.

---

## Gdy Zapis Nie Działa

Zazwyczaj oznacza to, że narzędzie wybrało niewłaściwą strukturę postaci (w pamięci może być kilka struktur przechodzących walidację, w tym pozostałości po poprzednich rozgrywkach).

1. **Otwórz ekran wyboru umiejętności lub przedmiotu** (ekran trzech opcji po awansie).
2. Kliknij **Zlokalizuj ponownie** i poczekaj na zielony pasek statusu.
3. Wróć do pól i **kliknij Zastosuj ponownie**.

Relokalizacja na ekranie wyboru pozwala wybrać aktualnie aktywną strukturę postaci i uniknąć starej (objaw: PID/base wskazuje porzuconą postać, odczyt się zgadza, ale gra się nie zmienia).

> Po zmianie klasy, restarcie gry lub nowej rozgrywce również warto najpierw kliknąć *Zlokalizuj ponownie*.

---

## Rozwiązywanie Problemów

| Objaw | Rozwiązanie |
| --- | --- |
| „Gra nie działa” / „Gra zamknięta” | Uruchom grę i wejdź do rozgrywki |
| Ciągle „Lokalizowanie…” | Pierwsze skanowanie trwa kilka sekund; jeśli trwa zbyt długo, kliknij *Zlokalizuj ponownie* |
| „Nie można otworzyć procesu (brak uprawnień?)” | Uruchom pomocnik jako Administrator |
| Zapis pokazuje sukces, ale gra się nie zmienia | Patrz *Gdy Zapis Nie Działa*: zlokalizuj ponownie na ekranie wyboru i zapisz jeszcze raz |
| Interfejs się zawiesza | Zamknij i otwórz pomocnik ponownie |

Plik logu: `gui.log` obok pliku wykonywalnego.  
Wybór języka zapisywany jest w `lang.txt` w tym samym folderze.

---

## Informacje Techniczne (dla utrzymujących)

Offsety względem bazy struktury postaci (zmierzone na v0.148.0):

| Pole | Offset | Uwagi |
| --- | --- | --- |
| Poziom | `0x4D8` | używany do walidacji |
| Złoto | `0x4F0` | zapisywalne |
| Reroll | `0x5A4` | zapisywalne, wspólne dla umiejętności/ekwipunku |
| Wygnanie | `0x14F4` | zapisywalne. **`0xBE0` to pole pochodne „wartość ekranowa + 1” — zapis do niego nie działa** |

- Struktura postaci jest lokalizowana po sygnaturze AOB (`1.0, 0.0, 1.0, 1.0, [36 bytes], -1.0`).
- Może być kilku kandydatów; wybierany jest **najwyższy adres** (aktywna postać leży w górnej części głównej sterty, stare struktury niżej).
- Offset Wygnania potwierdzono testem różnicowym: zapis 8 i jednokliknięcie zmienia wartość na 7.
- Kod: `Program.cs` (WinForms) + `I18n.cs` (tabela języków), projekt `AzerothPocket.csproj` (`net48`).

Kompilacja (Windows, .NET SDK):

```bash
dotnet build AzerothPocket.csproj -c Release
```

Wynik: `bin\Release\net48\AzerothPocket.exe` (pojedynczy plik exe).

---

## Podziękowania

Narzędzie oparte na oryginalnym trainerze **Ffive55**:  
[github.com/Ffive55/azeroth-survivors-trainer](https://github.com/Ffive55/azeroth-survivors-trainer) (gra 0.119.0 / build 77b20bb3).

AzerothPocket to lekka przeróbka dla gry **0.148.0**, zawierająca tylko trzy pola zasobów; offsety i logika lokalizacji zostały zmierzone od nowa. Dziękujemy Ffive55 za otwarty kod.

---

## Nota Prawna

Wyłącznie do nauki osobistej i **lokalnej gry jednoosobowej**. **Nie obsługuje trybu kooperacji.** Nie używaj do naruszania uczciwości gier online ani warunków korzystania z usługi.
