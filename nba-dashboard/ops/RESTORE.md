# Bring the server back

Do these in order on the Linux server. Stop at the first result that doesn't match and ask for help before going on. The old database is the one thing that can't be rebuilt quickly, so nothing new starts until it has two checked backups.

You need the reviewed release on `master` first. Allow an hour for steps 1 to 6. Step 7 can run for several hours by itself.

## 1. Stop the old worker as soon as the server boots

Docker restarts the old containers by itself, and the old worker starts downloading from the NBA straight away.

```bash
cd ~/nba-dashboard/nba-dashboard
docker compose stop worker
crontab -l
```

If `crontab -l` lists a .netBall job, run `crontab -e` and put `#` in front of that line.

## 2. Find the existing database

```bash
df -h ~
docker compose ls -a
docker volume ls
```

Expect a project called `nba-dashboard` and a volume called `nba-dashboard_postgres_data`. If either name is different or missing, stop here. Going on could start a second database on the same files and damage them.

## 3. Back it up twice

The first copy is the raw files, taken while the database is off. The second is a dump, restored into a throwaway container to prove it works. Each needs free disk space.

```bash
docker compose stop
mkdir -p -m 700 ~/netball-backup
docker run --rm -v nba-dashboard_postgres_data:/data:ro -v ~/netball-backup:/backup postgres:16 tar czf /backup/volume.tgz -C /data .
docker compose up -d --no-deps db
sleep 15
docker compose exec -T db sh -c 'exec pg_dump -Fc -U "$POSTGRES_USER" "$POSTGRES_DB"' > ~/netball-backup/netball.dump
docker compose exec -T db sh -c 'exec psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Atc "SELECT count(*) FROM \"Games\""'
```

Write down the number it prints. It was 35,266 or more in April 2026. Now restore the dump into a throwaway container and count again.

```bash
docker run -d --name netball-restore-test -e POSTGRES_PASSWORD=test postgres:16
sleep 15
docker exec -i netball-restore-test pg_restore -U postgres -d postgres --no-owner --exit-on-error < ~/netball-backup/netball.dump
docker exec netball-restore-test psql -U postgres -Atc 'SELECT count(*) FROM "Games"'
docker rm -f -v netball-restore-test
```

Both numbers must match. Then copy the `netball-backup` folder to another computer.

Now remove the old containers. This keeps the database. Never add `-v` here, because that deletes it.

```bash
docker compose down
docker volume ls
```

Expect `nba-dashboard_postgres_data` to still be listed.

If either `psql` command warns about a collation version mismatch, the Postgres image changed underneath the database. Stop and get the indexes rebuilt before going on.

## 4. Get the new version

```bash
git status --short
git rev-parse HEAD > ~/netball-backup/old-version.txt
git switch master
git pull --ff-only
sudo install -d -m 0755 /var/lib/netball/desk/public
dc() { docker compose -f docker-compose.yml -f compose.desk.yml "$@"; }
dc config --quiet
dc build
```

If `git status` lists changed files, stop and look at them first. `.env` stays as it is. The old setup exposed the database port, so if its password was simple, change it after step 5. Run `dc exec db sh -c 'exec psql -U "$POSTGRES_USER" -d "$POSTGRES_DB"'`, type `\password`, put the same password in `.env`, then run `dc up -d --wait db api`.

Define `dc` again whenever you open a new terminal.

## 5. Start the database and API

```bash
dc up -d --wait db api
dc exec -T db sh -c 'exec psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Atc "SELECT count(*) FROM \"Games\""'
curl -s http://localhost:5000/api/standings | head -c 300
```

Expect the same number of games as step 3. If the API reports unhealthy, run `dc logs --tail=80 api`. It now refuses to start when a database update fails.

## 6. Start the website

```bash
dc up -d frontend
curl -sI http://localhost:5173 | head -1
```

Expect `200 OK`, then open the public address. If the server answers here but the public address doesn't, the tunnel or proxy is on another machine or in its own container. Set `WEB_BIND` in `.env` to the server's LAN address and run `dc up -d frontend` again.

## 7. Fill in the missed games

`NBA_BACKFILL_START_DATE` in `.env` sets the oldest season covered. Seasons already finished are skipped. Each missing game takes about 15 seconds, so 500 games take about two hours.

```bash
dc run --rm --no-deps worker desk coverage
dc run -d --name netball-backfill worker backfill
docker logs -f netball-backfill
```

Ctrl-C stops watching, not the job. When it is done, check how it ended.

```bash
docker inspect -f '{{.State.Status}} {{.State.ExitCode}}' netball-backfill
dc run --rm --no-deps worker desk audit 2026
```

Expect `exited 0`, and an audit with no missing or incomplete games. Repeat the audit for each season you filled, using the year it started. If either check fails, run `docker rm netball-backfill` and start the backfill again. It skips the games it already has. [Audit and repair](README.md#audit-and-repair-stored-seasons) covers gaps that remain.

## 8. Turn on nightly updates

Only after both checks in step 7 pass.

```bash
docker rm netball-backfill
dc up -d worker
dc logs --tail=40 worker
```

Nightly jobs run between 5 and 6 AM Eastern. Some may also run right after the first start. Check the next morning that yesterday's games appear. Only then [turn on automatic editions](README.md#enable-automatic-editions-after-recovery).

## Going back

This release adds no database changes, so the old version still works with the same data. Its worker starts downloading by itself and its ports are open again, so use it only briefly.

```bash
dc down
git switch --detach "$(cat ~/netball-backup/old-version.txt)"
docker compose up -d --build db api frontend
```

Never run `docker compose down -v` from the old version. That deletes the database. The new version is protected from it.
