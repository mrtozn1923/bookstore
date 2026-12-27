type OrderStatus = "created" | "paid" | "shipped";

type Transition<From extends OrderStatus, To extends OrderStatus> = `${From} -> ${To}`;

// every status in the group that can move to To, except To itself
type TransitionsTo<Group extends OrderStatus, To extends Group> =
  Group extends To ? never : Transition<Group, To>;

type IntoShipped = TransitionsTo<OrderStatus, "shipped">;
export const next: IntoShipped = "paid -> shipped";
