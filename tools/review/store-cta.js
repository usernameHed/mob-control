// The shared play page (dashboard.belfiore.me/mobcontrol/play/iframe.html) is Luna's develop build: its install call
// only messages Luna's Playground editor. Opened on its own, the end tap should reach the store like the real ad does
// (Ugo, 2026-12-10): Google Play on Android, the App Store anywhere else. Inside the Playground (a parent frame) it is
// left alone.
(function wrap() {
  var playable = window.Luna && Luna.Unity && Luna.Unity.Playable;
  if (!playable || !playable.InstallFullGame) { setTimeout(wrap, 200); return; }
  if (playable.InstallFullGame.storeWrapped) { setTimeout(wrap, 1000); return; }
  var original = playable.InstallFullGame;
  playable.InstallFullGame = function () {
    try { original.apply(this, arguments); } catch (e) {}
    if (window.parent !== window) return;
    // a navigation, not window.open: the game calls this from its frame loop, outside the tap, where pop-ups are blocked
    location.href = /Android/i.test(navigator.userAgent)
      ? 'https://play.google.com/store/apps/details?id=com.vincentb.MobControl'
      : 'https://apps.apple.com/us/app/mob-control/id1562817072';
  };
  playable.InstallFullGame.storeWrapped = true;
  setTimeout(wrap, 1000);
})();
