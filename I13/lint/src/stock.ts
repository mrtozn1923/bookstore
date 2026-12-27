async function saveStock(isbn: string, quantity: number): Promise<boolean> {
  return isbn.length > 0 && quantity >= 0;
}

export function importLine(isbn: string, quantity: number) {
  saveStock(isbn, quantity);
}
