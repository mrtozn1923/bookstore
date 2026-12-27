export interface CartLine {
  title: string;
  unitPrice: number;
  quantity: number;
}

export function lineTotal(line: CartLine) {
  return line.unitPrice * line.quantity;
}

export function cheapest(lines: CartLine[]) {
  return lines.toSorted((a, b) => a.unitPrice - b.unitPrice).at(0);
}

export function isBulkOrder(lines: CartLine[]): boolean {
  return lines.reduce((sum, line) => sum + line.quantity, 0) >= 20;
}
