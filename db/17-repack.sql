/*
    Post 17 - REPACK on PostgreSQL 19 (RC 2). Run as bookstore_owner after schema.sql:
        psql -U bookstore_owner -d bookstore -f /lab/17-repack.sql
    The two-session part (REPACK CONCURRENTLY while another session writes) is in the post.
*/
\set ON_ERROR_STOP off
SELECT pg_size_pretty(pg_relation_size('stock_items')) AS fresh;
UPDATE stock_items SET quantity_on_hand = quantity_on_hand + 1;
VACUUM stock_items;
SELECT pg_size_pretty(pg_relation_size('stock_items')) AS after_update_and_vacuum;
REPACK stock_items;
SELECT pg_size_pretty(pg_relation_size('stock_items')) AS after_repack;
UPDATE stock_items SET quantity_on_hand = quantity_on_hand + 1;
VACUUM stock_items;
REPACK (CONCURRENTLY, VERBOSE) stock_items;
SELECT pg_size_pretty(pg_relation_size('stock_items')) AS after_repack_concurrently;
REPACK (ANALYZE) orders USING INDEX ix_orders_customer_id;
SELECT relname, n_dead_tup FROM pg_stat_user_tables WHERE relname = 'stock_items';
