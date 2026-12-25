# Edit the Morning Paper from Telegram

The Linux box picks the story and publishes it on its own. Telegram is a private remote control for one editor. It uses outbound [Bot API long polling](https://core.telegram.org/bots/api#getupdates). No Codex session, model API, inbound port or public webhook is needed.

## The morning routine

At about 6:30 AM Chicago time the bot sends a card when a draft becomes available. A fictional example looks like this.

> **Morning Paper · Dec 12**<br>
> Lead A · automatic<br>
>
> **B · 2 of 3**<br>
> Alex Lake scored 51<br>
> BAY 107 · ELM 116<br>
> Game 002demo002<br>
>
> ‹ Previous　 Next ›<br>
> Choose B<br>
> Reset to auto　 Hold

- Use **Previous** and **Next** to browse up to three stories. The lead stays unchanged until you tap **Choose**.
- On the selected story, tap **Add tagline** and reply directly to the prompt. For example, “A night the home crowd will remember.” Your exact words appear below the headline. One line, up to 120 UTF-16 units. Check spelling and factual claims yourself. The bot does no rewriting.
- **Edit tagline** and **Remove tagline** let you revise it. Switching leads, resetting, holding or a change to the lead’s facts clears the tagline. Opening a new card or navigating cancels a pending reply.
- **Hold** blocks publication. **Reset to auto** restores the automatic pick. Send /desk for a fresh card. Only the newest card accepts actions.
- Do nothing and the verified lead publishes at 7 AM Chicago time. Edits close then, including on a delayed publication. A changed shortlist places a manual pick on hold. An automatic pick can change after revalidation. With no qualifying story, or with facts still missing at 8:30 AM, an edition without a lead runs instead. A confirmed day without games runs at 7 AM. To stop either one, tap **Hold** before 7 AM. A Telegram outage leaves the last saved decision in force.

## One-time Linux setup

Use the [recovery guide](README.md) to set up the worker, frontend mounts and cron job. Skip the Codex and SSH editor steps. The extra service shares the desk directory, has no database connection string, and runs only the listener. It can start independently of ingestion.

1. Create a dedicated bot using [Telegram’s BotFather instructions](https://core.telegram.org/bots/tutorial#obtain-your-bot-token). Open the bot privately and press Start. Use a fresh bot with no webhook or other polling process.
2. On Linux, store the token alone in /etc/netball/telegram-token. Use a private editor and root-only file permissions. Keep it outside the repository, shell history, chat and screenshots. The Compose secret mounts it only in the Telegram service.
3. From nba-dashboard, run these commands in Bash. Use the same Compose project as the running stack.

```bash
dc() { docker compose -f docker-compose.yml -f compose.desk.yml --profile telegram "$@"; }
dc build telegram
dc run --rm --no-deps telegram desk telegram-id
```

4. Within two minutes, send the printed /start command with its random code in your private bot chat. Copy the returned TELEGRAM_OWNER_ID line into the server's .env. The pairing command only identifies the sender and does not grant access on its own.
5. Run `dc up -d --no-deps telegram`. Send /desk in Telegram. Expect a card or a waiting message. Check `dc logs --tail=30 telegram` for problems. Run only one listener. To stop chat control, run `dc stop telegram`. Publication continues.

The bot stores a private message ID, update offset, card version and active reply ID in the desk directory. It accepts selections only from the configured account in its private chat and checks the edition revision before saving. A disconnect around message delivery can duplicate a notification. Use /desk to check the saved decision. Telegram receives the shortlist and your replies, so keep credentials and sensitive information out of the chat.

## Offline check

Run `dotnet test tests/NbaDashboard.Api.Tests --filter FullyQualifiedName~Desk` from nba-dashboard. A simulated Telegram transport exercises the buttons, owner checks, delayed replies, restart and publication without real messages or credentials.
