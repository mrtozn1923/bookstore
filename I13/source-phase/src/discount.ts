import source discountModule from "./discount.wasm";

const { exports } = await WebAssembly.instantiate(discountModule);
const discounted = exports.discounted as (price: number, percent: number) => number;
console.log(discounted(45000, 10));

const again = await import.source("./discount.wasm");
console.log(again === discountModule, discountModule instanceof WebAssembly.Module);
