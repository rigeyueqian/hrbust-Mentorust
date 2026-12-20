use std::sync::{Arc,Mutex};
use crate::eap::Status;

// Only status crosses threads. Each worker owns its own Npcap handle.
pub struct SharedCapture(Mutex<Status>);
impl SharedCapture {
    pub fn new() -> Arc<Self> {Arc::new(Self(Mutex::new(Status::WaitingLoop)))}
    pub fn status(&self) -> Status {*self.0.lock().unwrap()}
    pub fn set_status(&self,status:Status){*self.0.lock().unwrap()=status;}
}
