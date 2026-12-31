# Before anyone else gets Sarv

While the owner tries Sarv out, these things are kept simple on purpose (their decision, 2027-01-01). Each has to be done
before Sarv is given to a student.

- [ ] **The age question.** Let `AgeRules.IsAsked` return true. That brings back the first card, "Who will use Sarv?", and the choice on
      the Learning page. The rules about which AI an age may use are still there and tested; until then everybody counts as an adult.
      Then put the card back into `tools/owner-check-stage-1.ps1`.
- [ ] **College and PhD under 18.** Decide whether those two levels are closed to them (results/stage-1d.md).
- [ ] **Claude Code and the email address.** Claude Code adds the account's email address to the first question of each conversation, and has no
      switch for it (results/stage-1.md). Look again whether it has one by then; else decide whether students are offered it.
- [ ] **Password fields on slow pages.** When a program has not said within 300 ms where its password fields are, the picture is sent with them
      in sight (results/stage-1c.md). Recommended: wait about a second, then send nothing, say why and offer Retry.
- [ ] Everything else that the design names for stage 5: PIN, installer, rules of the AI providers.
