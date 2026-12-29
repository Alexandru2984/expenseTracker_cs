/** Shown on the public page and in its structured data, so the two never disagree. */
export const questions = [
  { question: 'Costă ceva?', answer: 'Nu. Aplicația este gratuită și nu îți cere datele cardului.' },
  { question: 'Pot să o încerc fără cont?', answer: 'Da. Demo-ul deschide aplicația cu un an de cheltuieli inventate. Poți adăuga, modifica și șterge orice, iar la închiderea paginii totul dispare.' },
  { question: 'Trebuie să îmi conectez banca?', answer: 'Nu. Notezi cheltuielile de mână sau imporți extrasul de cont în format CSV, pe care îl descarci din aplicația băncii. Nu îți cerem niciodată parola de la bancă.' },
  { question: 'Plătește aplicația abonamentele în locul meu?', answer: 'Nu. Îți arată ce urmează și ține evidența, dar nu mută bani și nu anulează nimic la furnizori.' },
  { question: 'Ce se întâmplă cu datele mele?', answer: 'Rămân în contul tău. Le poți descărca oricând într-o arhivă sau poți șterge contul din Setări. Statistica de vizite nu primește sumele și numele pe care le introduci.' },
  { question: 'Merge pe telefon?', answer: 'Da. Deschizi pagina în browser și alegi „Adaugă la ecranul principal”, apoi pornește ca o aplicație obișnuită.' },
  { question: 'Pot folosi mai multe valute?', answer: 'Da: RON, EUR, USD, GBP și CHF. Totalurile rămân separate pe valută, iar pentru abonamente vezi și o estimare într-o singură valută.' }
]

export const calculatorQuestions = [
  { question: 'Sumele mele ajung undeva?', answer: 'Nu. Calculul se face în browserul tău. Lista ajunge într-un cont numai dacă îți creezi unul și confirmi acolo că vrei să o adaugi.' },
  { question: 'Cum trec un abonament plătit anual?', answer: 'Împarte prețul la 12. Un abonament de 120 de lei pe an înseamnă 10 lei pe lună.' },
  { question: 'Ce fac cu abonamentele în euro sau dolari?', answer: 'Scrie suma în lei care apare pe extrasul de cont. În aplicație poți păstra fiecare abonament în valuta lui.' },
  { question: 'Poate calculatorul să îmi anuleze un abonament?', answer: 'Nu. Îți arată cât costă. Anularea se face la furnizor, de obicei din setările contului de acolo.' }
]

export const budgetQuestions = [
  { question: 'Pornesc de la salariul brut sau net?', answer: 'De la net, adică suma care îți intră în cont. Adaugă și alte venituri regulate, cum ar fi tichetele de masă sau o chirie încasată.' },
  { question: 'Ce fac dacă nevoile trec de 50%?', answer: 'Alege o împărțire mai apropiată de situația ta, de exemplu 60/30/10, și caută întâi costurile fixe care se pot renegocia. Contează să rămână ceva și la economii.' },
  { question: 'Unde trec ratele la credite?', answer: 'Rata obligatorie intră la nevoi. Ce plătești în plus, ca să scapi mai repede de credit, intră la economii.' },
  { question: 'Venitul meu diferă de la o lună la alta. Ce sumă scriu?', answer: 'Scrie cea mai mică sumă din ultimele șase luni. În lunile mai bune, diferența poate merge direct la economii.' },
  { question: 'Sumele mele ajung undeva?', answer: 'Nu. Calculul se face în browserul tău și nu se salvează nimic.' }
]
