# Download each page only when it is opened
- Source: issue #293 https://github.com/Ajentica-ai/Recruitment.Gorilla/issues/293
- Type: improvement (priority low)
## Request
- The first download carries every page, the charts and the user guide.
- Split by route, measure before and after, keep an eye on it.
## Decisions
- React.lazy per page with one Suspense inside the shell, so the sidebar and topbar stay
- A reload button when a page's file is gone, as in a tab left open across a deploy
- Pointing at or focusing a sidebar item starts its download
- The visualizer is a dev dependency and runs only with npm run analyze
