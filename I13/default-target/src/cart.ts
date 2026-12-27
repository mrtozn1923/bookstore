interface CartLine {
  title: string;
  price: number;
}

const lines: CartLine[] = [
  { title: "Dune", price: 0.1 },
  { title: "Emma", price: 0.2 },
  { title: "Middlemarch", price: 0.3 },
];

const total = Math.sumPrecise(lines.map((line) => line.price));
export { total };
