// Please see documentation at https://learn.microsoft.com/aspnet/core/client-side/bundling-and-minification
// for details on configuring this project to bundle and minify static web assets.

// Write your JavaScript code.// Nice confirm popup for any form with a data-confirm message
(function () {
    var modalEl = document.getElementById('confirmModal');
    if (!modalEl || typeof bootstrap === 'undefined') return;

    var modal = new bootstrap.Modal(modalEl);
    var messageEl = document.getElementById('confirmModalMessage');
    var okBtn = document.getElementById('confirmModalOk');
    var pendingForm = null;

    document.addEventListener('submit', function (event) {
        var form = event.target;
        var message = form.getAttribute ? form.getAttribute('data-confirm') : null;
        if (!message) return;

        event.preventDefault();
        pendingForm = form;
        messageEl.textContent = message;
        modal.show();
    });

    okBtn.addEventListener('click', function () {
        if (!pendingForm) return;
        var form = pendingForm;
        pendingForm = null;
        modal.hide();
        form.submit(); // submit() skips the submit event, so there's no loop
    });

    modalEl.addEventListener('hidden.bs.modal', function () {
        pendingForm = null;
    });
})();