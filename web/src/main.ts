import { mount } from 'svelte';
import './app.css';
import App from './App.svelte';
import { session } from './lib/session.svelte';

void session.init();

export default mount(App, { target: document.getElementById('app')! });
