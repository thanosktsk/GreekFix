# GreekFix

Μικρό πρόγραμμα για Windows που διορθώνει αυτόματα λέξεις γραμμένες με λάθος πληκτρολόγιο, ελληνικά ή αγγλικά.

*A small Windows tray app that fixes words typed in the wrong keyboard layout (Greek ↔ English). [English below](#english).*

| Έγραψες | Γίνεται |
|---|---|
| `kalhm;era ti k;aneiw` | καλημέρα τι κάνεις |
| `to paid;i` | το παιδί |
| `ηελλο` | hello |

## Εγκατάσταση

1. Κατέβασε το `GreekFix.zip` από τα [Releases](../../releases/latest) και αποσυμπίεσέ το σε μόνιμο φάκελο, όχι στο Program Files.
2. Άνοιξε το `GreekFix.exe`. Το εικονίδιο «Aω» είναι δίπλα στο ρολόι, ίσως κάτω από το βελάκι **^**.
3. Για να ανοίγει μόνο του: δεξί κλικ στο εικονίδιο → «Εκκίνηση με τα Windows».

Το πρόγραμμα δεν έχει ψηφιακή υπογραφή, οπότε τα Windows μπορεί να βγάλουν προειδοποίηση. Αν προτιμάς, χτίσε το μόνος σου (δες παρακάτω).

**Χρειάζεται:** Windows 10 ή 11 (64-bit), ελληνικό και αγγλικό πληκτρολόγιο, και τον ορθογράφο των Windows για τις δύο γλώσσες.

## Χρήση

- Η λέξη διορθώνεται όταν πατάς κενό ή Enter, και αλλάζει και η γλώσσα του πληκτρολογίου.
- **Backspace αμέσως μετά από διόρθωση:** αναίρεση. Αν αναιρέσεις την ίδια λέξη δύο φορές, δεν διορθώνεται ξανά.
- **Δεξί κλικ → «Διόρθωση και στο Enter»:** κλείσ' το αν στέλνεις μηνύματα με Enter, γιατί εκεί η διόρθωση δεν αναιρείται.
- **Διπλό κλικ στο εικονίδιο:** παύση ή συνέχεια.
- **Δεξί κλικ → «Να μη διορθώνει στο …»:** εξαίρεση προγράμματος. Τα συνηθισμένα τερματικά, VS Code, Visual Studio και password managers εξαιρούνται από την αρχή.

## Πώς αποφασίζει

Τα ίδια πλήκτρα διαβάζονται και ως ελληνικά και ως αγγλικά, και οι δύο λέξεις ελέγχονται με τον ορθογράφο των Windows. Διορθώνει μόνο αν αυτή που φαίνεται δεν υπάρχει και υπάρχει η άλλη. Αν υπάρχουν και οι δύο (`to` / `το`), περιμένει την επόμενη λέξη.

Αν γράψεις μια αγγλική λέξη μέσα σε ελληνική φράση (`το εμαιλ`), αλλάζει μόνο αυτή. Αν ακολουθήσει και δεύτερη αγγλική, θεωρεί ότι όλη η φράση είναι αγγλική και αλλάζει και την αρχή της.

## Ιδιωτικότητα

Το GreekFix παρακολουθεί το πληκτρολόγιο, γιατί αλλιώς δεν μπορεί να βρει τις λάθος λέξεις.

- Δεν συνδέεται στο διαδίκτυο.
- Δεν αποθηκεύει όσα γράφεις. Εξαίρεση είναι οι λέξεις που αναίρεσες δύο φορές, στο `exceptions.txt`.
- Δεν ελέγχει ούτε διορθώνει λέξεις σε πεδία κωδικών που δηλώνονται ως τέτοια στα Windows.
- Αν αλλάξεις παράθυρο ή κάνεις κλικ την ώρα μιας διόρθωσης, το κείμενο που σβήστηκε μένει στη μνήμη, για να το αντιγράψεις από το μενού.
- Αν φτιάξεις αρχείο `diagnostics.log` δίπλα στο πρόγραμμα, γράφει εκεί μετρητές και αποφάσεις, ποτέ λέξεις ή πλήκτρα.

## Περιορισμοί

- Ξένα ονόματα ή λέξεις άλλης γλώσσας μπορεί να διορθωθούν λάθος (π.χ. «Kai» → «Και»).
- Δύο αγγλικές λέξεις στη σειρά αλλάζουν και την ελληνική αρχή της φράσης (π.χ. «το google drive» → «to google drive»).
- Δεν προσθέτει τόνους που δεν πληκτρολόγησες.
- Δεν δουλεύει σε προγράμματα που τρέχουν ως διαχειριστής, ούτε με πλήκτρα που στέλνουν άλλα προγράμματα (π.χ. απομακρυσμένη πρόσβαση).
- Έχει δοκιμαστεί σε Windows 11, στο Σημειωματάριο και στον Chrome.

## Build

Δεν χρειάζεται Visual Studio. Αρκεί ο compiler που έχουν ήδη τα Windows (.NET Framework 4):

```
build.cmd
build.cmd test
Tests.exe
Tests.exe gui
```

Το `Tests.exe` ελέγχει την αναγνώριση λέξεων. Το `Tests.exe gui` πληκτρολογεί σε δικό του παράθυρο, οπότε μην αγγίζεις το πληκτρολόγιο όσο τρέχει.

---

## English

GreekFix sits in the tray and watches for words typed in the wrong layout. It reads the same keystrokes as both Greek and English and checks both with the built-in Windows spell checker. If only the other reading is a real word, it replaces the text and switches the keyboard layout.

- **Install:** download `GreekFix.zip` from [Releases](../../releases/latest), extract it and run `GreekFix.exe`. The binary is unsigned, so Windows may warn you.
- **Requires:** Windows 10/11 x64, Greek and English layouts, and the Windows spell checker for both.
- **Undo:** press Backspace right after a correction. Corrections made on Enter cannot be undone; you can turn them off from the tray menu.
- **Privacy:** it uses a global keyboard hook, makes no network connections and does not store what you type, apart from words whose correction you undid twice (`exceptions.txt`).
- **Build:** run `build.cmd`. It uses the C# compiler that ships with Windows.

## License

[MIT](LICENSE)
