// The video room. Built into wwwroot/call.bundle.js with: npm run build (in this folder).
import { CallClient, LocalVideoStream, VideoStreamRenderer } from '@azure/communication-calling';
import { AzureCommunicationTokenCredential } from '@azure/communication-common';

const room = document.getElementById('room');
if (room) start(room);

function start(room) {
  const el = (id) => document.getElementById(id);
  const say = (text) => { el('call-status').textContent = text; };
  const antiforgery = room.querySelector('input[name=__RequestVerificationToken]').value;
  let call, camera, localView, localStream;
  let micOn = true, cameraOn = false;

  const post = (handler, body) => fetch(`?handler=${handler}`, {
    method: 'POST', headers: { RequestVerificationToken: antiforgery }, body,
  });

  async function getToken() {
    const response = await post('Token');
    if (!response.ok) throw new Error('The room is not open to you right now.');
    return response.json();
  }

  el('join').addEventListener('click', async () => {
    el('join').disabled = true;
    try {
      say('Connecting…');
      const first = await getToken();
      const credential = new AzureCommunicationTokenCredential({
        token: first.token,
        tokenRefresher: async () => (await getToken()).token,
        refreshProactively: true,
      });
      const client = new CallClient();
      const agent = await client.createCallAgent(credential, { displayName: first.name });
      const devices = await client.getDeviceManager();
      await devices.askDevicePermission({ audio: true, video: true });
      camera = (await devices.getCameras())[0];
      const options = {};
      if (camera) {
        localStream = new LocalVideoStream(camera);
        options.videoOptions = { localVideoStreams: [localStream] };
        cameraOn = true;
        await showLocal();
      }
      call = agent.join({ groupId: first.room }, options);
      call.on('stateChanged', () => {
        say(call.state === 'Connected' ? 'Connected' : call.state);
        if (call.state === 'Disconnected') left();
      });
      call.on('remoteParticipantsUpdated', (change) => {
        change.added.forEach(watch);
        change.removed.forEach((p) => tileFor(p, false)?.remove());
      });
      call.remoteParticipants.forEach(watch);
      el('controls').hidden = false;
      el('join').hidden = true;
      el('camera').disabled = !camera;
    } catch (e) {
      say(e.message || 'The call could not be started.');
      el('join').disabled = false;
    }
  });

  async function showLocal() {
    localView = await new VideoStreamRenderer(localStream).createView({ scalingMode: 'Crop' });
    tileFor({ identifier: { communicationUserId: 'me' }, displayName: 'You' }, true).prepend(localView.target);
  }

  function hideLocal() {
    localView?.dispose();
    localView = undefined;
  }

  function tileFor(person, create) {
    const key = JSON.stringify(person.identifier);
    let tile = [...el('tiles').children].find((t) => t.dataset.key === key);
    if (!tile && create) {
      tile = document.createElement('figure');
      tile.dataset.key = key;
      const name = document.createElement('figcaption');
      name.textContent = person.displayName || 'Participant';
      tile.append(name);
      el('tiles').append(tile);
    }
    return tile;
  }

  function watch(person) {
    tileFor(person, true);
    person.on('displayNameChanged', () => { tileFor(person, true).querySelector('figcaption').textContent = person.displayName; });
    const attach = (stream) => {
      let view;
      const update = async () => {
        if (stream.isAvailable && !view) {
          view = await new VideoStreamRenderer(stream).createView({ scalingMode: 'Fit' });
          tileFor(person, true).prepend(view.target);
        } else if (!stream.isAvailable && view) {
          view.target.remove();
          view.dispose();
          view = undefined;
        }
      };
      stream.on('isAvailableChanged', update);
      update();
    };
    person.videoStreams.forEach(attach);
    person.on('videoStreamsUpdated', (change) => change.added.forEach(attach));
  }

  el('mic').addEventListener('click', async () => {
    await (micOn ? call.mute() : call.unmute());
    micOn = !micOn;
    el('mic').textContent = micOn ? 'Mute' : 'Unmute';
  });

  el('camera').addEventListener('click', async () => {
    if (cameraOn) {
      await call.stopVideo(localStream);
      hideLocal();
    } else {
      await call.startVideo(localStream);
      await showLocal();
    }
    cameraOn = !cameraOn;
    el('camera').textContent = cameraOn ? 'Camera off' : 'Camera on';
  });

  el('leave').addEventListener('click', () => call.hangUp());

  function left() {
    hideLocal();
    el('tiles').replaceChildren();
    el('controls').hidden = true;
    say('You have left the call. Reload the page to join again.');
  }

  el('save-notes')?.addEventListener('click', async () => {
    const body = new URLSearchParams({ notes: el('notes').value });
    const response = await post('Notes', body);
    el('notes-status').textContent = response.ok ? 'Saved' : 'Not saved';
  });
}
