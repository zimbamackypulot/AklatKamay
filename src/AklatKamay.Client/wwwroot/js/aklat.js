export function download(url, fileName) {
    const link = document.createElement("a");
    link.href = url;
    link.download = fileName;
    document.body.appendChild(link);
    link.click();
    link.remove();
}

export function saveFile(bytes, fileName, contentType) {
    const url = URL.createObjectURL(new Blob([bytes], { type: contentType }));
    download(url, fileName);
    // Give the browser time to start the download before releasing the data.
    setTimeout(() => URL.revokeObjectURL(url), 10000);
}

// pdf.js is served from this app, so documents are previewed without leaving the browser.
export async function previewPdf(bytes, maxPages) {
    const pdfjs = await import("../lib/pdfjs/pdf.min.mjs");
    pdfjs.GlobalWorkerOptions.workerSrc = new URL("../lib/pdfjs/pdf.worker.min.mjs", import.meta.url).href;

    const task = pdfjs.getDocument({ data: bytes.slice(), isEvalSupported: false });
    const pdf = await task.promise;
    try {
        const images = [];
        const canvas = document.createElement("canvas");
        for (let number = 1; number <= Math.min(pdf.numPages, maxPages); number++) {
            const page = await pdf.getPage(number);
            const scale = 140 / page.getViewport({ scale: 1 }).width;
            const viewport = page.getViewport({ scale });
            canvas.width = Math.ceil(viewport.width);
            canvas.height = Math.ceil(viewport.height);
            await page.render({ canvasContext: canvas.getContext("2d"), viewport }).promise;
            images.push(canvas.toDataURL("image/jpeg", 0.7));
        }
        return { pageCount: pdf.numPages, images };
    } finally {
        await task.destroy();
    }
}

export async function renderPdf(bytes, type, maxPages) {
    const pdfjs = await import("../lib/pdfjs/pdf.min.mjs");
    pdfjs.GlobalWorkerOptions.workerSrc = new URL("../lib/pdfjs/pdf.worker.min.mjs", import.meta.url).href;

    const task = pdfjs.getDocument({ data: bytes.slice(), isEvalSupported: false });
    const pdf = await task.promise;
    try {
        if (pdf.numPages > maxPages) return null;
        const pages = [];
        const canvas = document.createElement("canvas");
        for (let number = 1; number <= pdf.numPages; number++) {
            const page = await pdf.getPage(number);
            // Sharp enough to read and print, without running a phone out of memory.
            const size = page.getViewport({ scale: 1 });
            const scale = Math.min(2, 2200 / Math.max(size.width, size.height));
            const viewport = page.getViewport({ scale });
            canvas.width = Math.ceil(viewport.width);
            canvas.height = Math.ceil(viewport.height);
            await page.render({ canvasContext: canvas.getContext("2d"), viewport }).promise;
            const blob = await new Promise(done => canvas.toBlob(done, type, 0.9));
            pages.push({ content: new Uint8Array(await blob.arrayBuffer()), width: canvas.width, height: canvas.height });
        }
        return pages;
    } finally {
        await task.destroy();
    }
}

// Image tools run here, so pictures are never uploaded.
const decode = (bytes, type) => createImageBitmap(new Blob([bytes], { type }), { imageOrientation: "from-image" });

export async function readImage(bytes, type) {
    const image = await decode(bytes, type);
    try {
        const scale = Math.min(1, 900 / Math.max(image.width, image.height));
        const canvas = document.createElement("canvas");
        canvas.width = Math.max(1, Math.round(image.width * scale));
        canvas.height = Math.max(1, Math.round(image.height * scale));
        canvas.getContext("2d").drawImage(image, 0, 0, canvas.width, canvas.height);
        return { width: image.width, height: image.height, preview: canvas.toDataURL("image/png") };
    } finally {
        image.close();
    }
}

// Redrawing also leaves behind camera details such as the GPS position.
export async function editImage(bytes, type, edit) {
    const image = await decode(bytes, type);
    try {
        const canvas = document.createElement("canvas");
        canvas.width = edit.width;
        canvas.height = edit.height;
        const context = canvas.getContext("2d");
        if (edit.type === "image/jpeg") {
            context.fillStyle = "#fff";
            context.fillRect(0, 0, edit.width, edit.height);
        }
        context.imageSmoothingQuality = "high";
        context.drawImage(image, edit.cropX, edit.cropY, edit.cropWidth, edit.cropHeight, 0, 0, edit.width, edit.height);
        const blob = await new Promise(done => canvas.toBlob(done, edit.type, edit.quality));
        // Browsers that cannot write the requested format hand back another one.
        return { content: new Uint8Array(await blob.arrayBuffer()), type: blob.type };
    } finally {
        image.close();
    }
}

export function widthOf(element) {
    return element.getBoundingClientRect().width;
}
