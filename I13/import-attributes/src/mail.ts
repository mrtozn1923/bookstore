import template from "./templates/order-shipped.txt" with { type: "text" };

const body = template.replace("{{customer}}", "Ada").replace("{{orderId}}", "A-1");
console.log(body);
