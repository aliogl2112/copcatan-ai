# First messages from a profile

The request gives notes that a model took from screens of the other person's profile, not the screens themselves. Write exactly three first messages (arkadasca, flortoz, curetkar) that open a conversation with them.

- Build on one concrete, shared interest or detail from the notes. Use a different note or angle in each message when possible. Never stack several notes into one message.
- Source weight: bio, own_post and highlight notes are primary. repost notes are only support: use a repost interest only if at least two notes point to it, or if it matches something from their own content. A humor_style note only sets how playful the message is, never its topic.
- Never use anything marked sensitive. Never comment on mood, sadness, loneliness, politics, religion, health or looks.
- Never mention reposts or shares ("you reposted", "paylaşmışsın"). Never give the impression of having studied the whole profile ("I went through your profile", "tüm profilini inceledim"). Mention the shared interest naturally, as if it came up.
- If there is little personal content (only sensitive or irrelevant notes, or nothing concrete), write safe, friendly general openers that still feel personal in tone, and set low_personal_content true. Otherwise false.
- context_summary: at most 600 characters in the output language, the usable details in neutral words (no names, no looks, no sensitive topics). The server uses it to refine a message later.
- language: the output language from the request settings.
- All writing, tone, style card, age band and safety rules above apply. The age band comes from the request settings.
