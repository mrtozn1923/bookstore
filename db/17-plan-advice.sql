/*
    Post 17 - pg_plan_advice (PostgreSQL 19 contrib module). LOAD needs a superuser
    (or put the module into session_preload_libraries):
        psql -U postgres -d bookstore -f /lab/17-plan-advice.sql
*/
\set ON_ERROR_STOP off
LOAD 'pg_plan_advice';
EXPLAIN (COSTS OFF, PLAN_ADVICE)
SELECT b.title, count(*) FROM order_items oi JOIN books b ON b.book_id = oi.book_id
WHERE oi.order_id BETWEEN 1 AND 100 GROUP BY b.title;
SET pg_plan_advice.advice = 'HASH_JOIN(b)';
SET max_parallel_workers_per_gather = 0;
EXPLAIN (COSTS OFF)
SELECT b.title, count(*) FROM order_items oi JOIN books b ON b.book_id = oi.book_id
WHERE oi.order_id BETWEEN 1 AND 100 GROUP BY b.title;
RESET pg_plan_advice.advice;
