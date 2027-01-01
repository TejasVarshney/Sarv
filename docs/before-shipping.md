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
- [ ] **Your own API and age.** Any API can be connected now. `AgeRules` lets every age use it, but each provider has its own rules about minors
      (OpenAI, Google, Anthropic and the others differ). Decide which providers each age may choose.
- [ ] **Kokoro's voices.** Only `tools/models.ps1` gets them (330 MB). The app has to offer the download as it does for understanding speech, and
      name the licences: Kokoro and MisakiSharp are Apache 2.0, ONNX Runtime is MIT.
- [ ] **Drawings that follow the page.** Off at the owner's wish until it works better (`SarvSettings.DrawingsFollow`). Decide whether it comes back.
- [ ] **Pictures and students under 18.** Pictures for the blackboard come from Wikipedia's articles, which are not made for children. Under 18,
      each has to be checked before it is shown: does it fit the lesson and the age (`WikipediaPictures`).
- [ ] **A contact address for Wikimedia.** Its rules want programs to say how their makers can be reached. Ours only says `teaching-app/1.0`
      (`WikipediaPictures.Program`). Put an address of the product there, never one of the owner's own.
- [ ] Everything else that the design names for stage 5: PIN, installer, rules of the AI providers.
