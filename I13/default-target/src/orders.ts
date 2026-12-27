const lines = [
  { orderId: "A-1", title: "Dune" },
  { orderId: "A-2", title: "Emma" },
  { orderId: "A-1", title: "Middlemarch" },
];

const titlesByOrder = new Map<string, string[]>();
for (const { orderId, title } of lines) {
  titlesByOrder.getOrInsertComputed(orderId, () => []).push(title);
}
export { titlesByOrder };
