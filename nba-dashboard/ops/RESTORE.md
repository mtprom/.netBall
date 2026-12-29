# Bring the server back

Do these in order on the Linux server. Stop at the first result that doesn't match and ask for help before going on. The old database is the one thing that can't be rebuilt quickly, so nothing new starts until it has two checked backups.

You need the reviewed release on `master` first. Allow an hour and a half for steps 0 to 6. Step 7 can run for several hours by itself.

## 0. Before you power it on, turn off the public address

The old website has a serious security hole, [CVE-2026-140097](https://github.com/advisories/GHSA-p4f5-76q4-ffq7). Anyone who can reach it can run their own code on it, and attackers are using this. Docker starts the old website again as soon as the server boots, so close the way in first. You can do all of this while the server is off.

1. **Cloudflare:** sign in, open `mtprom.dev`, then DNS. Write down or screenshot the `nba` record, then delete it.
2. **Router:** turn off every port forward that points at the server. Write them down first. Deleting the Cloudflare record doesn't close these.
3. **If you have a screen and keyboard for the server:** unplug its network cable and turn off its Wi-Fi if you can. Plug it back in after step 1. This is the safest option, because other devices at home can't reach the old site either.

Open `https://nba.mtprom.dev` on your phone with Wi-Fi off. It should not load, and shouldn't once the server is on either.

## 1. Stop the old website and worker as soon as the server boots

Docker restarts the old containers by itself. The old website is unsafe, and the old worker starts downloading from the NBA straight away.

```bash
cd ~/nba-dashboard/nba-dashboard
docker compose stop frontend worker
docker compose ps
crontab -l
```

`docker compose ps` should no longer list `frontend` or `worker`. `no crontab` is fine. If `crontab -l` lists a .netBall job, run `crontab -e` and put `#` in front of that line.

### Check whether anyone got in

Fixes for the hole came out on November 9, 2026, and attacks were seen from November 15. First find out whether the server was on at any time between November 9 and today.

```bash
journalctl --list-boots
last -x reboot shutdown | head -20
```

Some systems don't have `last`. The first list is enough then. If the server was off that whole time, go to step 2. Otherwise save what the old website left behind. Do this before step 3, which deletes it.

```bash
mkdir -p -m 700 ~/netball-backup
docker logs nba-dashboard-frontend-1 > ~/netball-backup/old-site.log 2>&1
docker diff nba-dashboard-frontend-1 > ~/netball-backup/old-site-files.txt
grep -nE '__vite-|/@fs/|serving allow list|_sw_rpc' ~/netball-backup/old-site.log
grep -vE '/node_modules/\.vite|/root/\.npm' ~/netball-backup/old-site-files.txt
docker ps -a
sudo ls -la ~/.ssh/authorized_keys /etc/sudoers.d
cat ~/.ssh/authorized_keys
```

Warning signs are:

- any line from the first `grep`
- new files you can't explain, above all under `/tmp` or `/root`. The folders themselves being listed is normal
- containers you don't recognize
- SSH keys that aren't yours, or new files in `/etc/sudoers.d`

If you see any of these, stop, unplug the server from the network and ask for help. Don't delete anything.

Finding nothing is a good sign but not proof, because the old website didn't log visits. It had no passwords of its own and no access to the server's files, but it could reach the database and your home network. If the server was on after November 9, change the database password after step 5, even if it was a strong one, and look for anything odd on other devices at home.

## 2. Find the existing database

```bash
df -h ~
docker compose ls -a
docker volume ls
```

Expect a project called `nba-dashboard`, with some containers exited and some running, and a volume called `nba-dashboard_postgres_data`. If either name is different or missing, stop here. Going on could start a second database on the same files and damage them.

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

Now do the same with the copy of the raw files.

```bash
dbuser=$(docker compose exec -T db printenv POSTGRES_USER)
dbname=$(docker compose exec -T db printenv POSTGRES_DB)
docker volume create netball-volume-test
docker run --rm -v netball-volume-test:/data -v ~/netball-backup:/backup:ro postgres:16 tar xzf /backup/volume.tgz -C /data
docker run -d --name netball-volume-test -v netball-volume-test:/var/lib/postgresql/data postgres:16
sleep 15
docker exec netball-volume-test psql -U "$dbuser" -d "$dbname" -Atc 'SELECT count(*) FROM "Games"'
docker rm -f -v netball-volume-test
docker volume rm netball-volume-test
```

All three numbers must match. Then copy the `netball-backup` folder to another computer.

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

If `git status` lists changed files, stop and look at them first. `.env` stays as it is.

Define `dc` again whenever you open a new terminal.

## 5. Start the database and API

```bash
dc up -d --wait db api
dc exec -T db sh -c 'exec psql -U "$POSTGRES_USER" -d "$POSTGRES_DB" -Atc "SELECT count(*) FROM \"Games\""'
curl -s http://localhost:5000/api/standings | head -c 300
```

Expect the same number of games as step 3. If the API reports unhealthy, run `dc logs --tail=80 api`. It now refuses to start when a database update fails.

The old setup exposed the database port. If the password was simple, or step 1 told you to change it, do that now. Open the database, type `\password`, enter the new password twice, then type `\q`.

```bash
dc exec db sh -c 'exec psql -U "$POSTGRES_USER" -d "$POSTGRES_DB"'
```

Put the same password in `.env` as `DB_PASSWORD`, then restart both.

```bash
dc up -d --wait db api
```

## 6. Start the website

```bash
dc up -d frontend
sleep 5
curl -sI http://localhost:5173 | grep -iE '^(HTTP|Server)'
```

Expect `200 OK` and `Server: nginx`. The old website doesn't say `nginx`, so if that is missing, leave the public address off.

Now turn the public address back on. Add the `nba` record in Cloudflare again exactly as you wrote it down. Only turn on a router port forward if your proxy needs it, and never one for 5173, 5000 or 5432. Then open `https://nba.mtprom.dev`.

If the server answers here but the public address doesn't, the tunnel or proxy is on another machine or in its own container. Set `WEB_BIND` in `.env` to the server's LAN address and run `dc up -d frontend` again.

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

A warning about an orphan container called `netball-backfill` is normal. Expect `exited 0`, and an audit with no missing or incomplete games. Repeat the audit for each season you filled, using the year it started. If either check fails, run `docker rm netball-backfill` and start the backfill again. It skips the games it already has. [Audit and repair](README.md#audit-and-repair-stored-seasons) covers gaps that remain.

## 8. Turn on nightly updates

Only after both checks in step 7 pass.

```bash
docker rm netball-backfill
dc up -d worker
dc logs --tail=40 worker
```

Nightly jobs run between 5 and 6 AM Eastern. Some may also run right after the first start. Check the next morning that yesterday's games appear.

Automatic papers need a later fix for postponed games and scoreboard outages. Check that this version has it.

```bash
git merge-base --is-ancestor 4c0c62973ad8b17d46e2d44e2a9a2df4f1a95b33 HEAD && echo ready
```

Only if it prints `ready`, [turn on automatic editions](README.md#enable-automatic-editions-after-recovery). Any other result means wait.

## Going back

This release adds no database changes, so the old version still works with the same data. Its website is unsafe and its ports are open again, so turn the public address off first, as in step 0. These commands start only the old database and API. The site stays offline until the new version is back.

```bash
dc down
git switch --detach "$(cat ~/netball-backup/old-version.txt)"
docker compose up -d --build db api
```

Never start `frontend` from the old version, and never run a plain `docker compose up`, which starts everything. Never run `docker compose down -v` from the old version either. That deletes the database. The new version is protected from it.

To return to the new version, start its database and API again, then repeat steps 6 and 8.

```bash
docker compose down
git switch master
dc() { docker compose -f docker-compose.yml -f compose.desk.yml "$@"; }
dc up -d --build --wait db api
```

## If the database is damaged

Put the raw backup into a new volume and point the new version at it. The damaged volume is left alone. If you changed the password after the backup, put the old one back in `.env` first, then change it again as in step 5.

```bash
dc down
docker volume create nba-dashboard_restored
docker run --rm -v nba-dashboard_restored:/data -v ~/netball-backup:/backup:ro postgres:16 tar xzf /backup/volume.tgz -C /data
printf '\nDB_VOLUME=nba-dashboard_restored\n' >> .env
dc up -d --wait db api
```

Count the games as in step 5, then repeat steps 6 and 8. The old version ignores `DB_VOLUME` and would open the damaged volume, so don't go back to it after this.
