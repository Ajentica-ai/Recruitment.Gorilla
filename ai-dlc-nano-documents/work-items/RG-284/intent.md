# Tabs share one session without signing each other out
- Source: issue #284 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/284
- Type: bug (priority medium)
## Request
- Two tabs that renew the session at the same moment must both stay signed in.
- Signing out in one tab must sign the others out.
## Decisions
- Both a browser lock and a 30 s server grace period: browsers have no locks on plain http over the LAN
- A just-replaced token gets access only, never a second refresh token, and only while its replacement works
- Signing out ends the replacement too: before, a renewal under way at that moment kept the session alive
- Tabs also follow a sign-in, so a tab never keeps showing the person before
