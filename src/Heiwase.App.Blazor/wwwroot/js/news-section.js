const MOBILE_QUERY = '(max-width: 768px)';
const CENTER_LINE_MARGIN = '-50% 0px -50% 0px';

let current = null;

export function observe(grid, dotNetReference) {
    dispose();

    const query = window.matchMedia(MOBILE_QUERY);
    const crossing = new Set();
    let observer = null;
    let reported = null;

    const report = id => {
        if (id === reported) return;
        reported = id;
        dotNetReference.invokeMethodAsync('SetActiveArticleAsync', id).catch(() => { });
    };

    const start = () => {
        observer = new IntersectionObserver(entries => {
            entries.forEach(entry => {
                if (entry.isIntersecting) {
                    crossing.add(entry.target);
                } else {
                    crossing.delete(entry.target);
                }
            });

            const [active] = crossing;
            if (active) report(active.dataset.articleId);
        }, { rootMargin: CENTER_LINE_MARGIN });

        grid.querySelectorAll('.news-card').forEach(card => observer.observe(card));
    };

    const stop = () => {
        observer?.disconnect();
        observer = null;
        crossing.clear();
        report(null);
    };

    const onChange = () => {
        stop();
        if (query.matches) start();
    };

    query.addEventListener('change', onChange);
    if (query.matches) start();

    current = {
        teardown: () => {
            query.removeEventListener('change', onChange);
            observer?.disconnect();
        }
    };
}

export function dispose() {
    current?.teardown();
    current = null;
}
