export function parseStockFeed(json: string) {
  return JSON.parse(json);
}

function normalizeIsbn(value: string) {
  return value.replaceAll("-", "");
}

export const sameIsbn = (a: string, b: string) => normalizeIsbn(a) === normalizeIsbn(b);
