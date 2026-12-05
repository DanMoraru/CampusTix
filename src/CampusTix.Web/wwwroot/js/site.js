// Ask before submitting any form marked with data-confirm="question".
document.addEventListener('submit', function (e) {
    var form = e.target;
    var question = form.getAttribute && form.getAttribute('data-confirm');
    if (question && !window.confirm(question)) {
        e.preventDefault();
    }
});
