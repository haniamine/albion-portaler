// Map name search, shared by the /maps page. Same rules as MapSearch.cs in the client.
//
// Each word of the query is a case-insensitive regex. A map matches when its name
// matches every word, in any order and not necessarily side by side: "ce av" finds
// "Cetitos-Avixnum". A word that is not a valid regex is matched as plain text.

// The search starts once the query has this many characters (spaces not counted).
export const MIN_QUERY_LETTERS = 3;

const escapeRegex = (text: string) => text.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");

function wordRegex(word: string): RegExp {
  try {
    return new RegExp(word, "gi");
  } catch {
    return new RegExp(escapeRegex(word), "gi");
  }
}

// Null while the query is too short to search.
export function searchTerms(query: string): RegExp[] | null {
  const words = query.trim().split(/\s+/).filter(Boolean);
  return words.join("").length < MIN_QUERY_LETTERS ? null : words.map(wordRegex);
}

// Where the first match of a word starts, or -1.
function matchIndex(term: RegExp, name: string): number {
  term.lastIndex = 0;
  const match = term.exec(name);
  return match ? match.index : -1;
}

export function matchesAll(name: string, terms: RegExp[]): boolean {
  return terms.every((term) => matchIndex(term, name) >= 0);
}

// Names that start with the first word come first, then by name.
export function searchMaps<T extends { name: string }>(items: T[], query: string): T[] | null {
  const terms = searchTerms(query);
  if (!terms) return null;

  return items
    .filter((item) => matchesAll(item.name, terms))
    .map((item) => ({ item, at: matchIndex(terms[0], item.name) }))
    .sort((a, b) => a.at - b.at || a.item.name.localeCompare(b.item.name))
    .map(({ item }) => item);
}

// The name cut into plain and matched parts, for highlighting.
export function highlightParts(name: string, terms: RegExp[]): { text: string; hit: boolean }[] {
  const hits = new Array<boolean>(name.length).fill(false);
  for (const term of terms) {
    term.lastIndex = 0;
    for (const match of name.matchAll(term)) {
      for (let at = match.index; at < match.index + match[0].length; at++) hits[at] = true;
    }
  }

  const parts: { text: string; hit: boolean }[] = [];
  for (let at = 0; at < name.length; at++) {
    const last = parts.at(-1);
    if (last && last.hit === hits[at]) last.text += name[at];
    else parts.push({ text: name[at], hit: hits[at] });
  }
  return parts;
}
