/*
    Post 17 - PostgreSQL 19 (RC 2) query features. Run as bookstore_owner after schema.sql:
        psql -U bookstore_owner -d bookstore -f /lab/17-pg19.sql
    The cart table is created and dropped by the script.
*/
\set ON_ERROR_STOP off

/* 1. get-or-create: ON CONFLICT DO NOTHING returns nothing for an existing row, DO SELECT returns it */
CREATE TABLE carts (
    cart_id int GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    customer_id int NOT NULL UNIQUE REFERENCES customers (customer_id),
    created_at timestamptz NOT NULL DEFAULT now()
);
INSERT INTO carts (customer_id) VALUES (42)
ON CONFLICT (customer_id) DO SELECT
RETURNING cart_id, customer_id, old.cart_id IS NULL AS created;
INSERT INTO carts (customer_id) VALUES (42)
ON CONFLICT (customer_id) DO NOTHING
RETURNING cart_id;
INSERT INTO carts (customer_id) VALUES (42)
ON CONFLICT (customer_id) DO SELECT FOR UPDATE
RETURNING cart_id, customer_id, old.cart_id IS NULL AS created;
DROP TABLE carts;

/* 2. COPY TO JSON */
COPY (SELECT book_id, isbn, title FROM books WHERE book_id <= 3 ORDER BY book_id) TO STDOUT (FORMAT json);
COPY (SELECT book_id, title FROM books WHERE book_id <= 2 ORDER BY book_id) TO STDOUT (FORMAT json, FORCE_ARRAY);

/* 3. json_array() over an empty query: NULL up to 18, [] in 19 */
SELECT json_array(SELECT 1 WHERE false) AS empty_json_array;

/* 4. window functions with IGNORE NULLS */
SELECT order_id, shipped, lag(shipped) IGNORE NULLS OVER (ORDER BY order_id) AS previous_shipment
FROM (SELECT o.order_id, s.shipped_at::date AS shipped
      FROM orders o LEFT JOIN shipments s ON s.order_id = o.order_id
      WHERE o.customer_id = 2 ORDER BY o.order_id LIMIT 6) t;
