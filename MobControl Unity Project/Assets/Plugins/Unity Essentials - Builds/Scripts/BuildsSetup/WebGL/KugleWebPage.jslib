// Bridge C# -> page of the WebGL template "KugleFullScreen" (Unity Essentials - Builds/WebGLTemplates~).
// Each function only calls the page when it has the matching handler (window.KugleWebPage): with another
// template, nothing happens and nothing fails.
var KugleWebPageLib = {
  KugleWebPage_Register: function (receiverPtr) {
    var receiver = UTF8ToString(receiverPtr);
    if (window.KugleWebPage && window.KugleWebPage.register) {
      window.KugleWebPage.register(receiver);
    }
  },
  KugleWebPage_GameReady: function () {
    if (window.KugleWebPage && window.KugleWebPage.gameReady) {
      window.KugleWebPage.gameReady();
    }
  },
  KugleWebPage_ShowStartScreen: function () {
    if (window.KugleWebPage && window.KugleWebPage.showStartScreen) {
      window.KugleWebPage.showStartScreen();
    }
  },
  KugleWebPage_Reload: function () {
    window.location.reload();
  },
  KugleWebPage_IsMobile: function () {
    return /iPhone|iPad|iPod|Android/i.test(navigator.userAgent) || (navigator.maxTouchPoints > 1 && /Macintosh/.test(navigator.userAgent)) ? 1 : 0;
  },
};
mergeInto(LibraryManager.library, KugleWebPageLib);
