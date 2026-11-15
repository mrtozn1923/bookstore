# Post 17 - PostgreSQL 19 RC 2 primary + streaming standby for WAIT FOR LSN and sequence replication (PowerShell, repo root).
# Throwaway containers, separate from the bookstore-pg lab. Passwords are asked for, never written to a file.
$pw = Read-Host "postgres password for the throwaway containers"
$app = Read-Host "bookstore_app password"
docker network create bookstore-net
docker run -d --name bookstore-pg19 --network bookstore-net -p 55419:5432 -e POSTGRES_PASSWORD=$pw -v "${PWD}\db:/lab:ro" postgres:19rc2
Start-Sleep 8
docker exec bookstore-pg19 psql -U postgres -c "CREATE ROLE bookstore_owner LOGIN" -c "CREATE ROLE bookstore_app LOGIN PASSWORD '$app'" `
    -c "CREATE ROLE replicator LOGIN REPLICATION PASSWORD '$pw'" -c "CREATE DATABASE bookstore OWNER bookstore_owner"
docker exec bookstore-pg19 psql -U postgres -d bookstore `
    -c "ALTER DEFAULT PRIVILEGES FOR ROLE bookstore_owner IN SCHEMA public GRANT SELECT, INSERT, UPDATE, DELETE ON TABLES TO bookstore_app" `
    -c "ALTER DEFAULT PRIVILEGES FOR ROLE bookstore_owner IN SCHEMA public GRANT USAGE, SELECT ON SEQUENCES TO bookstore_app"
docker exec bookstore-pg19 psql -U bookstore_owner -d bookstore -q -f /lab/schema.sql
docker exec -u postgres bookstore-pg19 bash -c 'echo "host replication replicator all scram-sha-256" >> $PGDATA/pg_hba.conf'
docker exec bookstore-pg19 psql -U postgres -c "SELECT pg_reload_conf()"

# standby: base backup with -R (standby.signal + primary_conninfo), replay delayed by 3 s to simulate lag
docker run -d --name bookstore-standby --network bookstore-net -p 55420:5432 --entrypoint sleep postgres:19rc2 infinity
docker exec -u postgres -e PGPASSWORD=$pw bookstore-standby bash -c "mkdir -p /var/lib/postgresql/19 && pg_basebackup -h bookstore-pg19 -U replicator -D /var/lib/postgresql/19/docker -R -X stream -c fast && echo ""recovery_min_apply_delay = '3s'"" >> /var/lib/postgresql/19/docker/postgresql.auto.conf && pg_ctl -D /var/lib/postgresql/19/docker -l /tmp/standby.log start -w"

# read-your-writes from .NET
$env:BOOKSTORE_PG = "Host=localhost;Port=55419;Database=bookstore;Username=bookstore_app;Password=$app"
$env:BOOKSTORE_PG_STANDBY = "Host=localhost;Port=55420;Database=bookstore;Username=bookstore_app;Password=$app"
dotnet run --project src/Bookstore.PgLab -- read-your-writes

# sequence replication: promote the standby, then subscribe it to the primary's sequences
docker exec bookstore-standby psql -U postgres -c "SELECT pg_promote()"
docker exec bookstore-pg19 psql -U postgres -d bookstore -c "CREATE PUBLICATION bookstore_sequences FOR ALL SEQUENCES"
docker exec bookstore-standby psql -U postgres -d bookstore -c "CREATE SUBSCRIPTION bookstore_sequences CONNECTION 'host=bookstore-pg19 dbname=bookstore user=postgres password=$pw' PUBLICATION bookstore_sequences"

# clean up: docker rm -f bookstore-pg19 bookstore-standby; docker network rm bookstore-net
