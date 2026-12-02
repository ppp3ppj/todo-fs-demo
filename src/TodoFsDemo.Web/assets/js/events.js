import topbar from "topbar";

// Shows a thin progress bar at the top of the page while htmx requests are
// in flight (the htmx equivalent of Phoenix's phx:page-loading-start/stop).
//
// - Start on `htmx:beforeSend`: it only fires for requests that are really
//   sent. `htmx:beforeRequest` can be cancelled, which would leave the bar stuck.
// - Stop on `htmx:afterRequest`: it fires on success, error, abort and timeout,
//   and twice when the trigger element was swapped out, so in-flight requests
//   are tracked in a Set (add/delete are idempotent) and the bar hides only
//   when none are pending.
export function registerTopbar() {
  topbar.config({
    barColors: { 0: "#29d" },
    shadowColor: "rgba(0, 0, 0, .3)",
  });

  const pending = new Set();

  document.addEventListener("htmx:beforeSend", (event) => {
    pending.add(event.detail.xhr);
    topbar.show(400);
  });

  document.addEventListener("htmx:afterRequest", (event) => {
    pending.delete(event.detail.xhr);
    if (pending.size === 0) topbar.hide();
  });
}
