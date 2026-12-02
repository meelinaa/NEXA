"use strict";

const MAX_SIDE = 1280;     // Larger images would only take longer to send
const JPEG_QUALITY = 0.8;
const SEND_TIMEOUT = 3000; // Without a limit, a lost connection could block for minutes
const RETRY_DELAY = 1000;

// The access code comes from the QR code. Browsers never send this part of the address to a server.
const accessCode = location.hash.slice(1);

const video = document.getElementById("preview");
const startButton = document.getElementById("start");
const statusText = document.getElementById("status");
const remote = document.getElementById("remote");
const stateText = document.getElementById("nexa-state");
const stopButton = document.getElementById("stop");
const canvas = document.createElement("canvas");
const drawing = canvas.getContext("2d", { alpha: false });

let hasNewImage = false;
let onNewImage = () => { };

startButton.addEventListener("click", start);
stopButton.addEventListener("click", stopNexa);
document.addEventListener("visibilitychange", keepScreenOn);

if (!accessCode) {
    startButton.hidden = true;
    showStatus("The access code is missing. Scan the QR code in the NEXA window.", true);
} else {
    remote.hidden = false;
    watchState();
}

// The phone can stop all gestures at any time. There is deliberately no button to continue.
async function stopNexa() {
    const response = await fetch("/stop", { method: "POST", headers: { "Authorization": `Bearer ${accessCode}` } })
        .catch(() => null);
    if (!response || !response.ok) {
        stateText.textContent = "NEXA: the stop did not arrive. Press P on the PC.";
        stateText.classList.add("error");
    }
}

// Server-Sent Events over fetch, so that the access code stays in a header and never appears in an address
async function watchState() {
    try {
        const response = await fetch("/status", { headers: { "Authorization": `Bearer ${accessCode}` } });
        const reader = response.body.pipeThrough(new TextDecoderStream()).getReader();
        let buffer = "";
        for (;;) {
            const { value, done } = await reader.read();
            if (done) {
                break;
            }

            buffer += value;
            let end;
            while ((end = buffer.indexOf("\n\n")) >= 0) {
                const line = buffer.slice(0, end).split("\n").find(text => text.startsWith("data: "));
                buffer = buffer.slice(end + 2);
                if (line) {
                    showState(line.slice(6));
                }
            }
        }
    } catch {
        // The connection was lost. It is tried again below.
    }

    stateText.textContent = "NEXA: connection lost, trying again...";
    await wait(2000);
    watchState();
}

function showState(state) {
    const names = { Active: "active", Asleep: "asleep", Stopped: "STOPPED" };
    stateText.textContent = `NEXA: ${names[state] ?? state}`;
    stateText.classList.toggle("error", state === "Stopped");
    stopButton.disabled = state === "Stopped";
}

async function start() {
    startButton.disabled = true;
    let stream;

    try {
        stream = await navigator.mediaDevices.getUserMedia({
            audio: false,
            video: { facingMode: "user", width: { ideal: 1280 }, height: { ideal: 720 }, frameRate: { ideal: 30 } }
        });

        // For example, when another app uses the camera
        stream.getVideoTracks()[0].addEventListener("ended", () => stop("The phone has stopped the camera."));

        video.srcObject = stream;
        await video.play();
    } catch (error) {
        stop(`The camera could not be started: ${error.message}`);
        return;
    }

    if (video.srcObject !== stream) {
        return; // The camera has already stopped again
    }

    startButton.hidden = true;
    keepScreenOn();
    watchCamera(stream);
    await sendImages(stream);
}

// Notices every new image. Without this check, a camera that has stopped would send the same image again and
// again, and a frozen hand could control the PC.
function watchCamera(stream) {
    if (video.srcObject !== stream) {
        return;
    }

    hasNewImage = true;
    onNewImage();

    if ("requestVideoFrameCallback" in video) {
        video.requestVideoFrameCallback(() => watchCamera(stream));
        return;
    }

    // Older browsers: wait until the playback time has changed
    const lastTime = video.currentTime;
    const check = () => video.currentTime === lastTime ? requestAnimationFrame(check) : watchCamera(stream);
    requestAnimationFrame(check);
}

// Sends one image after another. If the connection is slow, older images are skipped.
async function sendImages(stream) {
    // If the camera is started again, this call ends, and a new one sends the new images. This must be checked after
    // every wait. Otherwise, the old call could replace onNewImage, and the new one would wait forever.
    while (video.srcObject === stream) {
        if (!hasNewImage) {
            await new Promise(resolve => onNewImage = resolve);
            continue;
        }

        hasNewImage = false;
        const response = await sendImage().catch(() => null); // Without a connection, there is no response

        if (video.srcObject !== stream) {
            return; // The camera was stopped in the meantime, and the website already shows why
        }

        if (!response) {
            showStatus("NEXA cannot be reached. Trying again...", true);
            await wait(RETRY_DELAY);
        } else if (response.ok) {
            showStatus("Connected. The camera images are sent to NEXA.");
        } else if (response.status === 401 || response.status === 403) {
            stop("This access code is no longer valid. Scan the QR code in the NEXA window again.");
            startButton.hidden = true;
        } else if (response.status === 409) {
            stop("NEXA only accepts one phone per start. Restart NEXA to use this one.");
            startButton.hidden = true;
        } else {
            showStatus(`NEXA rejected the image (error ${response.status}).`, true);
            await wait(RETRY_DELAY);
        }
    }
}

async function sendImage() {
    const scale = Math.min(1, MAX_SIDE / Math.max(video.videoWidth, video.videoHeight));
    canvas.width = Math.round(video.videoWidth * scale);
    canvas.height = Math.round(video.videoHeight * scale);
    drawing.drawImage(video, 0, 0, canvas.width, canvas.height);

    const image = await new Promise(resolve => canvas.toBlob(resolve, "image/jpeg", JPEG_QUALITY));
    const timeout = new AbortController();
    const timer = setTimeout(() => timeout.abort(), SEND_TIMEOUT);

    try {
        return await fetch("frame", {
            method: "POST",
            headers: { "Authorization": `Bearer ${accessCode}`, "Content-Type": "image/jpeg" },
            body: image,
            signal: timeout.signal
        });
    } finally {
        clearTimeout(timer);
    }
}

// Many phones stop the camera when the screen turns off. If the browser does not support this, the rest still works.
async function keepScreenOn() {
    if (video.srcObject && document.visibilityState === "visible") {
        try {
            await navigator.wakeLock.request("screen");
        } catch (error) {
            console.info("The screen cannot be kept on:", error.message);
        }
    }
}

function stop(message) {
    video.srcObject?.getTracks().forEach(track => track.stop());
    video.srcObject = null;
    startButton.hidden = false;
    startButton.disabled = false;
    showStatus(message, true);
}

function showStatus(message, isError = false) {
    statusText.textContent = message;
    statusText.classList.toggle("error", isError);
}

function wait(milliseconds) {
    return new Promise(resolve => setTimeout(resolve, milliseconds));
}
