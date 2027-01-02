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
> Hold

- Send /desk for a fresh card. Previous and Next browse up to ten ranked stories without changing the draft. Choose promotes a story. Brief 1 and Brief 2 insert it behind the lead, and Demote removes it from the front. A vacant earlier slot fills first.
- Next headline cycles generated wording. Edit headline (160 UTF-16 units), Edit intro (500) and Add tagline (120, lead only) take one plain line as a direct reply to the latest prompt. Check the updated card. The tagline moves the intro to the opening paragraph. Moving a story preserves its copy. A new card, navigation or a draft change expires the prompt.
- For numbers, use the featured scorer and the verified total, such as “Lake scored 51 points”, or repeat the exact headline, result or summary. Review claims yourself. Checks flag unfamiliar names, numbers and comparison words but cannot verify arbitrary prose. Corrections retire affected edits and retain private history. If the lead disappears, the highest ranked remaining story takes over. Check /desk for refreshed evidence.
- Hold blocks every retry until Release hold. Editing closes at 7 AM Chicago time. The desk targets 7 AM and can publish without a lead from 8:30 until 9 AM if verification remains blocked. An outage can prevent publication. Demoted and unplaced picks appear in the Reading Room with their current headline and intro. Taglines apply only to the lead. Polling is independent of publication.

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
