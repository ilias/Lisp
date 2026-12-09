export function showToast(message, { type = "success", duration = 4000 } = {}) {
  let region = document.getElementById("toast-region");
  if (!region) {
    region = document.createElement("div");
    region.id = "toast-region";
    region.className = "toast-region";
    region.setAttribute("role", "region");
    region.setAttribute("aria-label", "Notifications");
    document.body.append(region);
  }
  const toast = document.createElement("div");
  toast.className = `toast toast-${type}`;
  toast.setAttribute("role", type === "error" ? "alert" : "status");
  toast.textContent = message;
  region.append(toast);
  window.setTimeout(() => {
    toast.classList.add("toast-leaving");
    window.setTimeout(() => toast.remove(), 180);
  }, duration);
  return toast;
}

export function showConfirm(message, {
  title = "Please confirm",
  confirmLabel = "Confirm",
  cancelLabel = "Cancel",
  destructive = false,
} = {}) {
  const dialog = document.getElementById("confirm-dialog");
  const titleElement = document.getElementById("confirm-dialog-title");
  const messageElement = document.getElementById("confirm-dialog-message");
  const confirmButton = document.getElementById("confirm-dialog-confirm");
  const cancelButton = document.getElementById("confirm-dialog-cancel");
  titleElement.textContent = title;
  messageElement.textContent = message;
  confirmButton.textContent = confirmLabel;
  cancelButton.textContent = cancelLabel;
  confirmButton.classList.toggle("danger", destructive);
  return new Promise(resolve => {
    const finish = value => {
      dialog.close();
      confirmButton.removeEventListener("click", confirmHandler);
      cancelButton.removeEventListener("click", cancelHandler);
      dialog.removeEventListener("cancel", cancelEventHandler);
      dialog.removeEventListener("keydown", keyHandler);
      resolve(value);
    };
    const confirmHandler = () => finish(true);
    const cancelHandler = () => finish(false);
    const cancelEventHandler = event => {
      event.preventDefault();
      finish(false);
    };
    const keyHandler = event => {
      if (event.key === "Escape") {
        event.preventDefault();
        finish(false);
      }
    };
    confirmButton.addEventListener("click", confirmHandler);
    cancelButton.addEventListener("click", cancelHandler);
    dialog.addEventListener("cancel", cancelEventHandler);
    dialog.addEventListener("keydown", keyHandler);
    dialog.showModal();
  });
}

export function showPrompt(message, {
  title = "Enter a value",
  label = "Value",
  value = "",
  confirmLabel = "Save",
  cancelLabel = "Cancel",
} = {}) {
  const dialog = document.getElementById("prompt-dialog");
  const titleElement = document.getElementById("prompt-dialog-title");
  const messageElement = document.getElementById("prompt-dialog-message");
  const input = document.getElementById("prompt-dialog-input");
  const labelElement = document.getElementById("prompt-dialog-label");
  const confirmButton = document.getElementById("prompt-dialog-confirm");
  const cancelButton = document.getElementById("prompt-dialog-cancel");
  titleElement.textContent = title;
  messageElement.textContent = message;
  labelElement.textContent = label;
  input.value = value;
  confirmButton.textContent = confirmLabel;
  cancelButton.textContent = cancelLabel;
  return new Promise(resolve => {
    const finish = result => {
      dialog.close();
      confirmButton.removeEventListener("click", confirmHandler);
      cancelButton.removeEventListener("click", cancelHandler);
      dialog.removeEventListener("cancel", cancelEventHandler);
      dialog.removeEventListener("keydown", keyHandler);
      resolve(result);
    };
    const confirmHandler = () => finish(input.value);
    const cancelHandler = () => finish(null);
    const cancelEventHandler = event => {
      event.preventDefault();
      finish(null);
    };
    const keyHandler = event => {
      if (event.key === "Escape") {
        event.preventDefault();
        finish(null);
      }
    };
    confirmButton.addEventListener("click", confirmHandler);
    cancelButton.addEventListener("click", cancelHandler);
    dialog.addEventListener("cancel", cancelEventHandler);
    dialog.addEventListener("keydown", keyHandler);
    dialog.showModal();
    input.focus();
    input.select();
  });
}
